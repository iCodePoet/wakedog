namespace WakeDog.Core;

public abstract record ListeningEvent
{
    public sealed record Listening(string Microphone) : ListeningEvent;

    /// <param name="Denied">The privacy settings block the microphone.</param>
    public sealed record WaitingForMicrophone(bool Denied) : ListeningEvent;

    public sealed record Heard(ChunkResult Result) : ListeningEvent;

    /// <summary>The session ended by itself.</summary>
    public sealed record Failed(string Reason) : ListeningEvent;
}

/// <summary>Listens for a fixed set of words on a thread of its own, until it is disposed.</summary>
public sealed class ListeningSession : IDisposable
{
    private readonly ModelStore _store;
    private readonly IReadOnlyList<ModelManifest> _words;
    private readonly IMicrophoneSource _source;
    private readonly Action<ListeningEvent> _onEvent;
    private readonly CancellationTokenSource _stop = new();
    private volatile WakeSettings _settings;

    /// <param name="onEvent">Called on the session's thread.</param>
    internal ListeningSession(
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

    private void Run()
    {
        try
        {
            using var listener = new WordListener(
                new WakeWordEngine(_words.ToDictionary(word => word.Id, word => _store.WordModel(word.Id))),
                _words, _settings);
            new MicrophoneLoop(_source)
            {
                OnOpen = listener.ResetAudio,
                OnAudio = samples =>
                {
                    listener.Settings = _settings;
                    listener.Feed(samples, result => Send(new ListeningEvent.Heard(result)));
                },
                OnListening = microphone => Send(new ListeningEvent.Listening(microphone)),
                OnWaiting = denied => Send(new ListeningEvent.WaitingForMicrophone(denied)),
            }.Run(_stop.Token);
        }
        catch (Exception error)
        {
            Send(new ListeningEvent.Failed(error.Message));
        }
    }

    private void Send(ListeningEvent happened)
    {
        if (!_stop.IsCancellationRequested) _onEvent(happened);
    }
}
