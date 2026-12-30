using System.Collections.Concurrent;
using WakeDog.Core;

namespace WakeDog.Tests;

public sealed class WakeWordListenerTests
{
    private readonly BlockingCollection<WakeWordDetection> _heard = [];
    private readonly BlockingCollection<ListenerState> _states = [];

    public WakeWordListenerTests()
    {
        TestFiles.RequireModels();
        // The tests expect the events on the listener's own thread, as in a console app.
        SynchronizationContext.SetSynchronizationContext(null);
    }

    private WakeWordListener Listener(IMicrophoneSource source)
    {
        var listener = new WakeWordListener(() => source, [new WakeWord(TestFiles.WordModel("hey_jarvis"))]);
        listener.Detected += _heard.Add;
        listener.StateChanged += _states.Add;
        return listener;
    }

    private static T Next<T>(BlockingCollection<T> happened)
    {
        Assert.True(happened.TryTake(out var next, TimeSpan.FromSeconds(30)), "Nothing happened");
        return next;
    }

    [Fact]
    public void HearsAWordUntilItIsStopped()
    {
        using var listener = Listener(new RecordingSource("hey_jarvis_synth.wav", speed: 4));
        Assert.Equal(ListenerState.Stopped, listener.State);
        listener.Start();
        listener.Start();
        Assert.Equal(ListenerState.Starting, Next(_states));
        Assert.Equal(ListenerState.Listening, Next(_states));
        Assert.Equal("hey_jarvis_v0.1", Next(_heard).Word);
        Assert.NotEmpty(listener.Scores);

        listener.Stop();
        Assert.Equal(ListenerState.Stopped, Next(_states));
        Assert.Empty(listener.Scores);
        while (_heard.TryTake(out _)) { }
        Thread.Sleep(500);
        Assert.Empty(_heard);
        Assert.Empty(_states);
    }

    [Fact]
    public void TheMicrophoneIsFreeAfterStopAlsoInsideAnEvent()
    {
        var source = new CountingSource(new RecordingSource("hey_jarvis_synth.wav", speed: 4));
        using var listener = Listener(source);
        using var openAfterStop = new BlockingCollection<int>();
        var restart = true;
        listener.Detected += _ =>
        {
            listener.Stop();
            var open = source.Open;
            // The second round starts from inside an event.
            if (restart) listener.Start();
            restart = false;
            openAfterStop.Add(open);
        };
        listener.Start();
        Assert.Equal(0, Next(openAfterStop));
        Assert.Equal(0, Next(openAfterStop));

        listener.Start();
        SpinWait.SpinUntil(() => source.Open == 1, TimeSpan.FromSeconds(30));
        listener.Stop();
        Assert.Equal(0, source.Open);
        Assert.Equal(ListenerState.Stopped, listener.State);
    }

    [Fact]
    public void SaysWhyItCannotHear()
    {
        var source = new RecordingSource("hey_jarvis_synth.wav", speed: 4) { Denied = true };
        using var listener = Listener(source);
        listener.Start();
        Assert.Equal(ListenerState.Starting, Next(_states));
        Assert.Equal(ListenerState.MicrophoneDenied, Next(_states));
        source.Denied = false;
        Assert.Equal(ListenerState.Listening, Next(_states));
        source.DeviceId = null;
        Assert.Equal(ListenerState.WaitingForMicrophone, Next(_states));
    }

    [Fact]
    public void UsesTheUiThread()
    {
        var context = new QueueContext();
        SynchronizationContext.SetSynchronizationContext(context);
        using var listener = Listener(new RecordingSource("hey_jarvis_synth.wav", speed: 4));
        var thread = 0;
        listener.Detected += _ => thread = Environment.CurrentManagedThreadId;
        listener.Start();
        while (_heard.Count == 0) Next(context.Queue)();
        Assert.Equal(Environment.CurrentManagedThreadId, thread);

        // What was already on its way when it was stopped does not arrive.
        SpinWait.SpinUntil(() => context.Queue.Count > 0, TimeSpan.FromSeconds(30));
        listener.Stop();
        var heard = _heard.Count;
        while (context.Queue.TryTake(out var action)) action();
        Assert.Equal(heard, _heard.Count);
        SynchronizationContext.SetSynchronizationContext(null);
    }

    [Fact]
    public void CanBeDisposedInsideAnEvent()
    {
        var listener = Listener(new RecordingSource("hey_jarvis_synth.wav", speed: 4));
        using var disposed = new ManualResetEventSlim();
        listener.Detected += _ =>
        {
            listener.Dispose();
            disposed.Set();
        };
        listener.Start();
        Assert.True(disposed.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        Assert.Throws<ObjectDisposedException>(listener.Start);
    }

    private sealed class QueueContext : SynchronizationContext
    {
        public BlockingCollection<Action> Queue { get; } = [];
        public override void Post(SendOrPostCallback callback, object? state) => Queue.Add(() => callback(state));
    }

    /// <summary>Counts how many microphones are open.</summary>
    private sealed class CountingSource(IMicrophoneSource source) : IMicrophoneSource
    {
        private int _open;
        public int Open => Volatile.Read(ref _open);
        public string? DefaultDeviceId => source.DefaultDeviceId;

        IMicrophone IMicrophoneSource.Open(Action<short[]> onSamples)
        {
            var microphone = new Counted(source.Open(onSamples), () => Interlocked.Decrement(ref _open));
            Interlocked.Increment(ref _open);
            return microphone;
        }

        private sealed class Counted(IMicrophone microphone, Action onClose) : IMicrophone
        {
            public string DeviceId => microphone.DeviceId;
            public string DeviceName => microphone.DeviceName;

            public void Dispose()
            {
                microphone.Dispose();
                onClose();
            }
        }
    }
}
