using System.Collections.ObjectModel;
using WakeDog.Core;

namespace WakeDog;

/// <summary>
/// Finds wake words in audio that you already have, such as a recording or a call.
/// To listen to the microphone, use WakeWordListener from the WakeDog package.
///
/// Not thread-safe: use one instance from one thread at a time.
/// </summary>
public sealed class WakeWordDetector : IDisposable
{
    /// <summary>The audio has to have this many samples per second.</summary>
    public const int SampleRate = WakeWordEngine.SampleRate;

    /// <summary>A word that was just heard is ignored for this long, because one spoken word scores high several times.</summary>
    private const int CooldownMs = 2000;

    private readonly WakeWordEngine _engine;
    private readonly Dictionary<string, (double Threshold, DetectionPolicy Policy)> _words;
    private readonly short[] _pending = new short[WakeWordEngine.ChunkSamples];
    private int _pendingCount;
    private long _chunks;

    /// <exception cref="InvalidModelException">A model cannot be used. The message says why.</exception>
    public WakeWordDetector(params IEnumerable<WakeWord> words)
    {
        var list = words.ToList();
        if (list.Count == 0) throw new ArgumentException("There has to be at least one word", nameof(words));
        if (list.DistinctBy(word => word.Name).Count() < list.Count)
            throw new ArgumentException("Every word needs a different name", nameof(words));
        _words = list.ToDictionary(word => word.Name, word => (word.Threshold, new DetectionPolicy(triggerFrames: 1, CooldownMs)));
        Scores = ReadOnlyDictionary<string, float>.Empty;
        _engine = new WakeWordEngine(list.Select(word => (word.Name, word.Model)));
    }

    /// <summary>
    /// The latest score of every word, from 0 to 1, by name. It changes every 80 ms of audio and is empty before the first.
    /// Show it while you look for a good threshold. The dictionary itself never changes, so another thread may read it.
    /// </summary>
    public IReadOnlyDictionary<string, float> Scores { get; private set; }

    /// <summary>Continues with the next samples and returns the words that were heard in them, which usually are none.</summary>
    /// <param name="samples">Any number of 16-bit samples of 16 kHz mono audio.</param>
    public IReadOnlyList<WakeWordDetection> Process(ReadOnlySpan<short> samples)
    {
        List<WakeWordDetection>? heard = null;
        while (!samples.IsEmpty)
        {
            var count = Math.Min(samples.Length, _pending.Length - _pendingCount);
            samples[..count].CopyTo(_pending.AsSpan(_pendingCount));
            samples = samples[count..];
            _pendingCount += count;
            if (_pendingCount < _pending.Length) break;
            _pendingCount = 0;

            var scores = _engine.Process(_pending);
            var nowMs = _chunks++ * WakeWordEngine.ChunkMilliseconds;
            foreach (var (name, score) in scores)
            {
                var (threshold, policy) = _words[name];
                if (policy.Accept(score, threshold, nowMs)) (heard ??= []).Add(new WakeWordDetection(name, score));
            }
            Scores = scores;
        }
        return heard ?? (IReadOnlyList<WakeWordDetection>)[];
    }

    /// <summary>Forgets the audio so far. Call it before audio that does not follow it, such as another recording.</summary>
    public void Reset()
    {
        _pendingCount = 0;
        _chunks = 0;
        foreach (var name in _words.Keys)
            _words[name] = (_words[name].Threshold, new DetectionPolicy(triggerFrames: 1, CooldownMs));
        _engine.Reset();
    }

    public void Dispose() => _engine.Dispose();
}
