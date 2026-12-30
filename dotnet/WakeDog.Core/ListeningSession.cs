using System.Collections.Concurrent;
using System.Diagnostics;

namespace WakeDog.Core;

/// <summary>The system does not let this app use the microphone.</summary>
public sealed class MicrophoneDeniedException(Exception? inner = null) : Exception("The microphone is blocked", inner);

/// <summary>An open microphone that delivers audio until it is disposed.</summary>
public interface IMicrophone : IDisposable
{
    string DeviceId { get; }
    string DeviceName { get; }
}

/// <summary>Where the audio comes from. Tests replace the microphone with a recording.</summary>
public interface IMicrophoneSource
{
    /// <summary>The id of the microphone that the system uses by default now, or null when there is none.</summary>
    string? DefaultDeviceId { get; }

    /// <summary>
    /// Opens the default microphone. It calls <paramref name="onSamples"/> with 16 kHz mono audio, on any thread.
    /// </summary>
    /// <exception cref="MicrophoneDeniedException">The privacy settings block it.</exception>
    IMicrophone Open(Action<short[]> onSamples);
}

public abstract record ListeningEvent
{
    public sealed record Listening(string Microphone) : ListeningEvent;

    /// <param name="Denied">The privacy settings block the microphone.</param>
    public sealed record WaitingForMicrophone(bool Denied) : ListeningEvent;

    public sealed record Heard(ChunkResult Result) : ListeningEvent;

    /// <summary>The session ended by itself.</summary>
    public sealed record Failed(string Reason) : ListeningEvent;
}

/// <summary>
/// Listens for a fixed set of words until it is disposed.
///
/// Everything runs on one thread. When the microphone is unplugged, the default microphone changes
/// or audio stops arriving, for example after the computer slept, the microphone is opened again.
/// </summary>
public sealed class ListeningSession : IDisposable
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestSilence = TimeSpan.FromSeconds(3);

    private readonly ModelStore _store;
    private readonly IReadOnlyList<ModelManifest> _words;
    private readonly IMicrophoneSource _source;
    private readonly Action<ListeningEvent> _onEvent;
    private readonly CancellationTokenSource _stop = new();
    private volatile WakeSettings _settings;

    // Only used on the session's thread.
    private IMicrophone? _microphone;
    private BlockingCollection<short[]> _audio = NewQueue();
    private long _lastAudio;

    /// <param name="onEvent">Called on the session's thread.</param>
    public ListeningSession(
        ModelStore store, IReadOnlyList<ModelManifest> words, WakeSettings settings,
        IMicrophoneSource source, Action<ListeningEvent> onEvent)
    {
        _store = store;
        _words = words;
        _settings = settings;
        _source = source;
        _onEvent = onEvent;
        new Thread(Run) { IsBackground = true, Name = "WakeDog listening" }.Start();
    }

    /// <summary>Changes to thresholds apply right away. The set of words is fixed.</summary>
    public WakeSettings Settings { set => _settings = value; }

    /// <summary>Returns right away. The microphone closes a moment later.</summary>
    public void Dispose() => _stop.Cancel();

    /// <summary>A few seconds of audio. If the computer cannot keep up, the rest is dropped.</summary>
    private static BlockingCollection<short[]> NewQueue() => new(boundedCapacity: 256);

    private void Run()
    {
        try
        {
            using var listener = new WordListener(
                new WakeWordEngine(
                    _store.CommonModel(CommonRole.Melspectrogram),
                    _store.CommonModel(CommonRole.Embedding),
                    _words.ToDictionary(word => word.Id, word => _store.WordModel(word.Id))),
                _words, _settings);
            Listen(listener);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            Send(new ListeningEvent.Failed(error.Message));
        }
        finally
        {
            Close();
        }
    }

    private void Listen(WordListener listener)
    {
        Open(listener);
        var lastCheck = Stopwatch.GetTimestamp();
        while (true)
        {
            if (_audio.TryTake(out var samples, (int)CheckInterval.TotalMilliseconds, _stop.Token))
            {
                _lastAudio = Stopwatch.GetTimestamp();
                listener.Settings = _settings;
                listener.Feed(samples, result => Send(new ListeningEvent.Heard(result)));
            }
            if (Stopwatch.GetElapsedTime(lastCheck) < CheckInterval) continue;
            lastCheck = Stopwatch.GetTimestamp();
            if (_microphone is null || _microphone.DeviceId != _source.DefaultDeviceId
                || Stopwatch.GetElapsedTime(_lastAudio) > LongestSilence)
            {
                Open(listener);
            }
        }
    }

    private void Open(WordListener listener)
    {
        Close();
        // Audio of the old microphone can still arrive, and it goes to the old queue.
        var audio = _audio = NewQueue();
        listener.ResetAudio();
        _lastAudio = Stopwatch.GetTimestamp();
        try
        {
            _microphone = _source.Open(samples => audio.TryAdd(samples));
            Send(new ListeningEvent.Listening(_microphone.DeviceName));
        }
        catch (Exception error)
        {
            // Listen() tries again.
            Send(new ListeningEvent.WaitingForMicrophone(error is MicrophoneDeniedException));
        }
    }

    private void Close()
    {
        try
        {
            _microphone?.Dispose();
        }
        catch (Exception)
        {
            // An unplugged microphone can fail to close, and there is nothing left to do about it.
        }
        _microphone = null;
    }

    private void Send(ListeningEvent happened)
    {
        if (!_stop.IsCancellationRequested) _onEvent(happened);
    }
}
