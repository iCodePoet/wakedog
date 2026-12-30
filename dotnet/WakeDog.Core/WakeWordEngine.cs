using Microsoft.ML.OnnxRuntime;

namespace WakeDog.Core;

/// <summary>
/// Streaming wake word detection with openWakeWord models.
///
/// Audio goes in as 80 ms chunks and one 0..1 score per word comes out. The sessions are created
/// once and reused, and the two expensive steps (melspectrogram and embedding) run once per chunk
/// however many words are active. The steps are described in spec/README.md.
///
/// Not thread-safe: use one instance from one thread at a time.
/// </summary>
internal sealed class WakeWordEngine : IDisposable
{
    public const int SampleRate = 16_000;
    public const int ChunkSamples = 1_280;
    public const int ChunkMilliseconds = 80;

    internal const int EmbeddingSize = 96;
    private const int RawContext = 480;
    private const int MelFrames = 76;
    private const int MelBins = 32;

    private readonly OnnxModel _melspectrogram;
    private readonly OnnxModel _embedding;
    private readonly Dictionary<string, WordModel> _words = [];

    private readonly float[] _raw = new float[RawContext + ChunkSamples];
    private int _rawCount;
    private readonly float[] _mel = new float[MelFrames * MelBins];

    /// <summary>The latest embeddings, oldest first.</summary>
    private readonly float[] _history;
    private int _historyCount;

    /// <param name="words">Maps a word id to its .onnx file. The two models that every word needs are built in.</param>
    public WakeWordEngine(IReadOnlyDictionary<string, string> words)
        : this(words.Select(word => (word.Key, (Func<OnnxModel>)(() => new OnnxModel(word.Value)))))
    {
    }

    public WakeWordEngine(IEnumerable<(string Id, byte[] Model)> words)
        : this(words.Select(word => (word.Id, (Func<OnnxModel>)(() => new OnnxModel(word.Model)))))
    {
    }

    private WakeWordEngine(IEnumerable<(string Id, Func<OnnxModel> Open)> words)
    {
        try
        {
            _melspectrogram = new OnnxModel(BuiltIn("melspectrogram.onnx"));
            _embedding = new OnnxModel(BuiltIn("embedding_model.onnx"));
            foreach (var (id, open) in words) _words[id] = new WordModel(open());
        }
        catch
        {
            Dispose();
            throw;
        }
        var frames = _words.Values.Select(word => word.Frames).DefaultIfEmpty(1).Max();
        _history = new float[frames * EmbeddingSize];
        Reset();
    }

    /// <summary>One of the files in spec/models/.</summary>
    private static byte[] BuiltIn(string name)
    {
        using var stream = typeof(WakeWordEngine).Assembly.GetManifestResourceStream(name)!;
        var model = new byte[stream.Length];
        stream.ReadExactly(model);
        return model;
    }

    /// <summary>Forgets all audio heard so far.</summary>
    public void Reset()
    {
        _rawCount = 0;
        _historyCount = 0;
        Array.Fill(_mel, 1f);
    }

    /// <summary>
    /// Feeds <see cref="ChunkSamples"/> samples of 16 kHz mono audio and returns the score of each word.
    /// A word scores 0 until enough audio has been heard to fill its input.
    /// </summary>
    public Dictionary<string, float> Process(ReadOnlySpan<short> chunk)
    {
        if (chunk.Length != ChunkSamples)
            throw new ArgumentException($"Expected {ChunkSamples} samples, got {chunk.Length}", nameof(chunk));
        UpdateRaw(chunk);
        UpdateMelspectrogram();
        UpdateEmbedding();
        var scores = new Dictionary<string, float>(_words.Count);
        foreach (var (id, word) in _words)
        {
            scores[id] = _historyCount < word.Frames ? 0 : word.Score(_history.AsMemory(^(word.Frames * EmbeddingSize)..));
        }
        return scores;
    }

    private void UpdateRaw(ReadOnlySpan<short> chunk)
    {
        // Keep the last 30 ms of the previous chunk, since each melspectrogram frame looks back.
        var kept = Math.Min(_rawCount, RawContext);
        Array.Copy(_raw, _rawCount - kept, _raw, 0, kept);
        // The model expects 16-bit sample values as floats, not values scaled to -1..1.
        for (var i = 0; i < chunk.Length; i++) _raw[kept + i] = chunk[i];
        _rawCount = kept + chunk.Length;
    }

    private void UpdateMelspectrogram() => _melspectrogram.Run(_raw.AsMemory(0, _rawCount), [1, _rawCount], output =>
    {
        if (output.Length % MelBins != 0 || output.Length > _mel.Length)
            throw new InvalidModelException($"Unexpected melspectrogram size: {output.Length}");
        var target = Append(_mel, output.Length);
        for (var i = 0; i < output.Length; i++) target[i] = output[i] / 10 + 2;
    });

    private void UpdateEmbedding()
    {
        _embedding.Run(_mel, [1, MelFrames, MelBins, 1], output =>
        {
            if (output.Length != EmbeddingSize) throw new InvalidModelException($"Unexpected embedding size: {output.Length}");
            output.CopyTo(Append(_history, output.Length));
        });
        _historyCount = Math.Min(_historyCount + 1, _history.Length / EmbeddingSize);
    }

    /// <summary>Drops the oldest <paramref name="count"/> values and returns the room for the new ones at the end.</summary>
    private static Span<float> Append(float[] values, int count)
    {
        Array.Copy(values, count, values, 0, values.Length - count);
        return values.AsSpan(^count..);
    }

    /// <summary>Opens the file, checks that it is a word model this engine can run, and runs it once.</summary>
    /// <exception cref="InvalidModelException">It is not. The message says why.</exception>
    public static void ValidateWordModel(string path)
    {
        using var model = new WordModel(new OnnxModel(path));
        var score = model.Score(new float[model.Frames * EmbeddingSize]);
        if (score is not (>= 0 and <= 1))
            throw new InvalidModelException($"The model's output is {score}, not a score from 0 to 1");
    }

    public void Dispose()
    {
        // The constructor calls this too when a model cannot be opened.
        _melspectrogram?.Dispose();
        _embedding?.Dispose();
        foreach (var word in _words.Values) word.Dispose();
    }
}

/// <summary>One loaded ONNX model with one float input.</summary>
internal sealed class OnnxModel : IDisposable
{
    public delegate void OutputReader(ReadOnlySpan<float> output);

    private readonly InferenceSession _session;
    private readonly RunOptions _runOptions = new();
    private readonly string[] _inputNames;
    private readonly string[] _outputNames;

    public OnnxModel(string path) : this(options => new InferenceSession(path, options))
    {
    }

    public OnnxModel(byte[] model) : this(options => new InferenceSession(model, options))
    {
    }

    private OnnxModel(Func<SessionOptions, InferenceSession> open)
    {
        // The models are small, so one thread is fast enough and saves energy.
        using var options = new SessionOptions { IntraOpNumThreads = 1, InterOpNumThreads = 1 };
        try
        {
            _session = open(options);
        }
        catch (OnnxRuntimeException error)
        {
            throw new InvalidModelException(error.Message);
        }
        _inputNames = [.. _session.InputNames];
        _outputNames = [.. _session.OutputNames.Take(1)];
    }

    public IReadOnlyDictionary<string, NodeMetadata> Inputs => _session.InputMetadata;

    /// <summary>Gives the first output to <paramref name="read"/>, which must not keep it.</summary>
    public void Run(Memory<float> input, long[] shape, OutputReader read)
    {
        try
        {
            using var value = OrtValue.CreateTensorValueFromMemory(OrtMemoryInfo.DefaultInstance, input, shape);
            using var outputs = _session.Run(_runOptions, _inputNames, [value], _outputNames);
            var type = outputs[0].GetTensorTypeAndShape().ElementDataType;
            if (type != Microsoft.ML.OnnxRuntime.Tensors.TensorElementType.Float)
                throw new InvalidModelException($"Expected float output, found {type}");
            read(outputs[0].GetTensorDataAsSpan<float>());
        }
        catch (OnnxRuntimeException error)
        {
            throw new InvalidModelException(error.Message);
        }
    }

    public void Dispose()
    {
        _runOptions.Dispose();
        _session.Dispose();
    }
}

/// <summary>A per-word model: the latest <see cref="Frames"/> embeddings in, one score out.</summary>
internal sealed class WordModel : IDisposable
{
    /// <summary>About 20 seconds. A larger value means the file is not a wake word model.</summary>
    private const int MaxFrames = 256;

    private readonly OnnxModel _model;
    private readonly long[] _shape;

    public int Frames { get; }

    /// <param name="model">This disposes it.</param>
    public WordModel(OnnxModel model)
    {
        _model = model;
        try
        {
            if (_model.Inputs.Count != 1) throw new InvalidModelException($"Expected one input, found {_model.Inputs.Count}");
            var input = _model.Inputs.Values.Single();
            if (!input.IsTensor || input.ElementType != typeof(float)
                || input.Dimensions is not [1 or -1, >= 1 and <= MaxFrames, WakeWordEngine.EmbeddingSize])
            {
                var found = input.IsTensor ? $"{input.ElementType.Name} [{string.Join(", ", input.Dimensions)}]" : "no tensor";
                throw new InvalidModelException($"Expected float input [1, frames, {WakeWordEngine.EmbeddingSize}], found {found}");
            }
            Frames = input.Dimensions[1];
            _shape = [1, Frames, WakeWordEngine.EmbeddingSize];
        }
        catch
        {
            _model.Dispose();
            throw;
        }
    }

    public float Score(Memory<float> embeddings)
    {
        var score = float.NaN;
        _model.Run(embeddings, _shape, output =>
        {
            if (output.Length != 1) throw new InvalidModelException($"Expected one output score, found {output.Length}");
            score = output[0];
        });
        return score;
    }

    public void Dispose() => _model.Dispose();
}
