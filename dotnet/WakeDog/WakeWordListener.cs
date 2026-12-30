using System.Collections.ObjectModel;
using WakeDog.Audio;
using WakeDog.Core;

namespace WakeDog;

/// <summary>What a <see cref="WakeWordListener"/> is doing.</summary>
public enum ListenerState
{
    Stopped,

    /// <summary>It opens the microphone.</summary>
    Starting,
    Listening,

    /// <summary>There is no microphone, or it cannot be used. It tries again every few seconds.</summary>
    WaitingForMicrophone,

    /// <summary>The privacy settings of the system block the microphone. It tries again every few seconds.</summary>
    MicrophoneDenied,

    /// <summary>It stopped because of <see cref="WakeWordListener.Error"/>.</summary>
    Failed,
}

/// <summary>
/// Listens to the default microphone and tells you when it hears one of your words.
///
/// The events arrive on the thread that called <see cref="Start"/> if that is the UI thread of WPF, WinForms, Avalonia
/// or a similar framework, and otherwise on a background thread. The methods can be called from any thread.
/// </summary>
public sealed class WakeWordListener : IDisposable
{
    private readonly Func<IMicrophoneSource> _openMicrophones;
    private readonly WakeWordDetector _detector;
    private readonly Lock _lock = new();
    private volatile Session? _session;

    /// <summary>Of the latest session. Two sessions must not use the detector at the same time.</summary>
    private Thread? _thread;
    private bool _disposed;

    private volatile ListenerState _state;
    private volatile Exception? _error;
    private volatile IReadOnlyDictionary<string, float> _scores = ReadOnlyDictionary<string, float>.Empty;

    /// <summary>Loads the models, which takes a moment. Listening begins with <see cref="Start"/>.</summary>
    /// <exception cref="InvalidModelException">A model cannot be used. The message says why.</exception>
    /// <exception cref="PlatformNotSupportedException">This is neither Windows nor Linux.</exception>
    public WakeWordListener(params IEnumerable<WakeWord> words) : this(SystemMicrophones(), words)
    {
    }

    internal WakeWordListener(Func<IMicrophoneSource> openMicrophones, IEnumerable<WakeWord> words)
    {
        _openMicrophones = openMicrophones;
        _detector = new WakeWordDetector(words);
    }

    private static Func<IMicrophoneSource> SystemMicrophones()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("WakeWordListener needs Windows or Linux. WakeWordDetector takes audio from anywhere.");
        return () => OperatingSystem.IsWindows() ? new WasapiMicrophoneSource() : new LinuxMicrophoneSource();
    }

    /// <summary>A word was heard.</summary>
    public event Action<WakeWordDetection>? Detected;

    /// <summary><see cref="State"/> has changed.</summary>
    public event Action<ListenerState>? StateChanged;

    public ListenerState State => _state;

    /// <summary>Why <see cref="State"/> is <see cref="ListenerState.Failed"/>, and otherwise null.</summary>
    public Exception? Error => _error;

    /// <summary>
    /// The latest score of every word, from 0 to 1, by name. It is empty until audio arrives.
    /// Show it while you look for a good threshold.
    /// </summary>
    public IReadOnlyDictionary<string, float> Scores => _scores;

    /// <summary>Opens the microphone and returns right away. Does nothing when it is already listening.</summary>
    public void Start()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_session is not null && _state != ListenerState.Failed) return;
            _error = null;
            _state = ListenerState.Starting;
            var session = _session = new Session(this, SynchronizationContext.Current);
            var previous = _thread;
            _thread = new Thread(() => session.Run(previous)) { IsBackground = true, Name = "WakeDog listening" };
            _thread.Start();
        }
    }

    /// <summary>
    /// Lets go of the microphone, so that when this returns, you can record with it, for example to hear what the user
    /// says after the word. No events arrive any more until <see cref="Start"/>.
    /// </summary>
    public void Stop()
    {
        Session? session;
        Thread? thread;
        lock (_lock)
        {
            (session, thread) = (_session, _thread);
            _session = null;
        }
        if (session is null) return;
        session.Stop();
        // An event handler can call this on the session's own thread, which then ends right after the handler.
        if (thread != Thread.CurrentThread) thread?.Join();
        _scores = ReadOnlyDictionary<string, float>.Empty;
        SetState(ListenerState.Stopped);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
        }
        Stop();
        if (_thread is not { IsAlive: true } thread) _detector.Dispose();
        else
        {
            // An event handler called this, so the detector is still in use further up.
            ThreadPool.QueueUserWorkItem(_ =>
            {
                thread.Join();
                _detector.Dispose();
            });
        }
    }

    private void SetState(ListenerState state)
    {
        if (_state == state) return;
        _state = state;
        StateChanged?.Invoke(state);
    }

    /// <summary>From <see cref="WakeWordListener.Start"/> to <see cref="WakeWordListener.Stop"/>.</summary>
    private sealed class Session(WakeWordListener listener, SynchronizationContext? context)
    {
        private readonly CancellationTokenSource _stop = new();
        private MicrophoneLoop? _loop;
        private Thread? _thread;

        public void Run(Thread? previous)
        {
            previous?.Join();
            _thread = Thread.CurrentThread;
            Send(() => listener.StateChanged?.Invoke(ListenerState.Starting));
            var detector = listener._detector;
            var microphones = listener._openMicrophones();
            using var closeMicrophones = microphones as IDisposable;
            _loop = new MicrophoneLoop(microphones)
            {
                OnOpen = detector.Reset,
                OnAudio = Hear,
                OnListening = _ => Send(() => listener.SetState(ListenerState.Listening)),
                OnWaiting = denied => Send(() =>
                    listener.SetState(denied ? ListenerState.MicrophoneDenied : ListenerState.WaitingForMicrophone)),
            };
            _loop.Run(_stop.Token);
        }

        public void Stop()
        {
            _stop.Cancel();
            if (Thread.CurrentThread == _thread) _loop?.Close();
        }

        private void Hear(short[] samples)
        {
            var detector = listener._detector;
            IReadOnlyList<WakeWordDetection> heard;
            try
            {
                heard = detector.Process(samples);
            }
            catch (InvalidModelException error)
            {
                _stop.Cancel();
                Send(() =>
                {
                    listener._error = error;
                    listener.SetState(ListenerState.Failed);
                });
                return;
            }
            if (!_stop.IsCancellationRequested) listener._scores = detector.Scores;
            foreach (var detection in heard) Send(() => listener.Detected?.Invoke(detection));
        }

        /// <summary>Runs something where the user expects events, unless <see cref="WakeWordListener.Stop"/> was called before.</summary>
        private void Send(Action action)
        {
            void RunUnlessStopped()
            {
                if (ReferenceEquals(listener._session, this)) action();
            }
            if (context is null) RunUnlessStopped();
            else context.Post(_ => RunUnlessStopped(), null);
        }
    }
}
