namespace WakeDog;

/// <summary>Runs something once on the UI thread after a delay. Use it on the UI thread.</summary>
internal sealed class UiTimer(TimeSpan delay, Action<Action> onUiThread, Action action)
{
    private Timer? _timer;

    public bool IsRunning => _timer is not null;

    /// <summary>Starts the delay from the beginning.</summary>
    public void Restart()
    {
        Stop();
        Timer? timer = null;
        timer = new Timer(_ => onUiThread(() =>
        {
            // The timer can have been stopped while this was on its way to the UI thread.
            if (_timer is null || _timer != timer) return;
            Stop();
            action();
        }));
        _timer = timer;
        timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }
}
