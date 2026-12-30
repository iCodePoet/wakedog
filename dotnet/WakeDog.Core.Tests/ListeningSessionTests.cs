using System.Collections.Concurrent;
using WakeDog.Core;

namespace WakeDog.Tests;

public sealed class ListeningSessionTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly BlockingCollection<ListeningEvent> _events = [];

    public ListeningSessionTests() => TestFiles.RequireModels();

    public void Dispose() => _folder.Dispose();

    private ListeningSession Listen(RecordingSource source) => new(
        TestFiles.Store(_folder.Path, "hey_jarvis"), [TestFiles.Word("hey_jarvis")], WakeSettings.Default, source, _events.Add);

    private T WaitFor<T>(Func<T, bool>? matches = null) where T : ListeningEvent
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var next = _events.Take(timeout.Token);
            if (next is T found && matches?.Invoke(found) != false) return found;
            if (next is ListeningEvent.Failed failed) Assert.Fail(failed.Reason);
        }
    }

    [Fact]
    public void DetectsAWordAndStops()
    {
        using (Listen(new RecordingSource("hey_jarvis_synth.wav", speed: 4)))
        {
            Assert.Equal("Test recording", WaitFor<ListeningEvent.Listening>().Microphone);
            var heard = WaitFor<ListeningEvent.Heard>(heard => heard.Result.Detected.Count > 0);
            Assert.Equal("hey_jarvis", heard.Result.Detected[0].Id);
        }
        Thread.Sleep(300);
        while (_events.TryTake(out _)) { }
        Thread.Sleep(300);
        Assert.Empty(_events);
    }

    [Fact]
    public void FollowsTheDefaultMicrophone()
    {
        var source = new RecordingSource("weather_synth.wav") { DeviceId = null };
        using var session = Listen(source);
        Assert.False(WaitFor<ListeningEvent.WaitingForMicrophone>().Denied);

        source.DeviceId = "first";
        WaitFor<ListeningEvent.Listening>();
        source.DeviceId = "second";
        WaitFor<ListeningEvent.Listening>();
        Assert.Equal(2, source.Opened);
        WaitFor<ListeningEvent.Heard>();
    }

    [Fact]
    public void ContinuesOnceTheMicrophoneIsAllowed()
    {
        var source = new RecordingSource("weather_synth.wav") { Denied = true };
        using var session = Listen(source);
        Assert.True(WaitFor<ListeningEvent.WaitingForMicrophone>().Denied);
        source.Denied = false;
        WaitFor<ListeningEvent.Heard>();
    }

    [Fact]
    public void OpensAStalledMicrophoneAgain()
    {
        var source = new RecordingSource("weather_synth.wav");
        using var session = Listen(source);
        WaitFor<ListeningEvent.Heard>();
        source.Stalled = true;
        WaitFor<ListeningEvent.Listening>();
        source.Stalled = false;
        WaitFor<ListeningEvent.Heard>();
        Assert.True(source.Opened >= 2);
    }

    [Fact]
    public void SaysWhyItCannotStart()
    {
        var store = new ModelStore(_folder.Path, TestFiles.Catalog);
        using var session = new ListeningSession(
            store, [TestFiles.Word("hey_jarvis")], WakeSettings.Default, new RecordingSource("weather_synth.wav"), _events.Add);
        var happened = _events.Take(TestContext.Current.CancellationToken);
        Assert.NotEmpty(Assert.IsType<ListeningEvent.Failed>(happened).Reason);
    }
}
