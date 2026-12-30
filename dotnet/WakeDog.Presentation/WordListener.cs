using System.Diagnostics;

namespace WakeDog.Core;

/// <param name="RecentPeak">Highest score of about the last second, because one word only peaks for a moment.</param>
public readonly record struct WordScore(float Now, float RecentPeak);

/// <summary>What was heard in one 80 ms chunk of audio.</summary>
/// <param name="Detected">Ids of the words that were detected in this chunk, with their scores.</param>
/// <param name="Level">Loudness from 0 to 1.</param>
public sealed record ChunkResult(
    IReadOnlyDictionary<string, WordScore> Scores,
    IReadOnlyList<(string Id, float Score)> Detected,
    float Level,
    double ProcessingMs);

/// <summary>
/// Cuts incoming audio into chunks, scores them and decides which words were detected.
/// Not thread-safe: use one instance from one thread at a time.
/// </summary>
public sealed class WordListener : IDisposable
{
    private sealed record Word(DetectionPolicy Policy, double RecommendedThreshold)
    {
        public float[] Recent { get; } = new float[1000 / WakeWordEngine.ChunkMilliseconds];
    }

    private readonly WakeWordEngine _engine;
    private readonly Dictionary<string, Word> _words;
    private readonly short[] _pending = new short[WakeWordEngine.ChunkSamples];
    private int _pendingCount;
    private long _chunks;

    /// <summary>Changes to thresholds apply from the next chunk. The set of words is fixed.</summary>
    public WakeSettings Settings { get; set; }

    /// <param name="engine">The listener disposes it.</param>
    internal WordListener(WakeWordEngine engine, IEnumerable<ModelManifest> words, WakeSettings settings)
    {
        _engine = engine;
        Settings = settings;
        _words = words.ToDictionary(
            word => word.Id,
            word => new Word(new DetectionPolicy(settings.TriggerFrames, settings.CooldownMs), word.RecommendedThreshold));
    }

    /// <summary>Call after a gap in the audio, so that sound from before and after it is not joined.</summary>
    public void ResetAudio()
    {
        _pendingCount = 0;
        _engine.Reset();
    }

    /// <summary>Takes any number of 16 kHz mono samples and calls <paramref name="onChunk"/> for every full chunk.</summary>
    public void Feed(ReadOnlySpan<short> samples, Action<ChunkResult> onChunk)
    {
        while (!samples.IsEmpty)
        {
            var count = Math.Min(samples.Length, _pending.Length - _pendingCount);
            samples[..count].CopyTo(_pending.AsSpan(_pendingCount));
            samples = samples[count..];
            _pendingCount += count;
            if (_pendingCount < _pending.Length) return;
            _pendingCount = 0;
            onChunk(Process(_pending));
        }
    }

    private ChunkResult Process(ReadOnlySpan<short> chunk)
    {
        var started = Stopwatch.GetTimestamp();
        var raw = _engine.Process(chunk);
        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        var nowMs = _chunks * WakeWordEngine.ChunkMilliseconds;
        var scores = new Dictionary<string, WordScore>(raw.Count);
        List<(string, float)> detected = [];
        foreach (var (id, score) in raw)
        {
            var word = _words[id];
            word.Recent[_chunks % word.Recent.Length] = score;
            var threshold = Settings.Word(id)?.Threshold ?? word.RecommendedThreshold;
            if (word.Policy.Accept(score, threshold, nowMs)) detected.Add((id, score));
            scores[id] = new WordScore(score, word.Recent.Max());
        }
        _chunks++;
        return new ChunkResult(scores, detected, Loudness(chunk), elapsed);
    }

    /// <summary>Maps -60..0 dB, roughly a quiet room to very loud, onto 0..1.</summary>
    internal static float Loudness(ReadOnlySpan<short> chunk)
    {
        if (chunk.IsEmpty) return 0;
        var power = 0.0;
        foreach (var sample in chunk) power += (double)sample * sample;
        var rms = Math.Sqrt(power / chunk.Length) / short.MaxValue;
        return rms > 0 ? (float)Math.Clamp((20 * Math.Log10(rms) + 60) / 60, 0, 1) : 0;
    }

    public void Dispose() => _engine.Dispose();
}
