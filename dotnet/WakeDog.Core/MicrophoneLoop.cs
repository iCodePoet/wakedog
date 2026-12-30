using System.Collections.Concurrent;
using System.Diagnostics;

namespace WakeDog.Core;

/// <summary>The system does not let this app use the microphone.</summary>
internal sealed class MicrophoneDeniedException(Exception? inner = null) : Exception("The microphone is blocked", inner);

/// <summary>An open microphone that delivers audio until it is disposed.</summary>
internal interface IMicrophone : IDisposable
{
    string DeviceId { get; }
    string DeviceName { get; }
}

/// <summary>Where the audio comes from. Tests replace the microphone with a recording.</summary>
internal interface IMicrophoneSource
{
    /// <summary>The id of the microphone that the system uses by default now, or null when there is none.</summary>
    string? DefaultDeviceId { get; }

    /// <summary>
    /// Opens the default microphone. It calls <paramref name="onSamples"/> with 16 kHz mono audio, on any thread.
    /// </summary>
    /// <exception cref="MicrophoneDeniedException">The privacy settings block it.</exception>
    IMicrophone Open(Action<short[]> onSamples);
}

/// <summary>
/// Reads the default microphone. When it is unplugged, the default microphone changes or audio stops
/// arriving, for example after the computer slept, the microphone is opened again.
/// </summary>
internal sealed class MicrophoneLoop(IMicrophoneSource source)
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestSilence = TimeSpan.FromSeconds(3);

    private IMicrophone? _microphone;
    private BlockingCollection<short[]> _audio = NewQueue();
    private long _lastAudio;

    // All of these are called on the thread that calls Run().

    /// <summary>Called before the microphone is opened, also again, so that sound from before and after a gap is not joined.</summary>
    public required Action OnOpen { get; init; }

    /// <summary>Gets 16 kHz mono audio.</summary>
    public required Action<short[]> OnAudio { get; init; }

    /// <summary>Gets the name of the microphone that was opened.</summary>
    public required Action<string> OnListening { get; init; }

    /// <summary>Called every few seconds while there is no microphone. Gets whether the privacy settings block it.</summary>
    public required Action<bool> OnWaiting { get; init; }

    /// <summary>A few seconds of audio. If the computer cannot keep up, the rest is dropped.</summary>
    private static BlockingCollection<short[]> NewQueue() => new(boundedCapacity: 256);

    /// <summary>Returns once <paramref name="stop"/> is cancelled, after it closed the microphone.</summary>
    public void Run(CancellationToken stop)
    {
        try
        {
            Open();
            var lastCheck = Stopwatch.GetTimestamp();
            while (!stop.IsCancellationRequested)
            {
                if (_audio.TryTake(out var samples, (int)CheckInterval.TotalMilliseconds, stop))
                {
                    _lastAudio = Stopwatch.GetTimestamp();
                    OnAudio(samples);
                }
                if (Stopwatch.GetElapsedTime(lastCheck) < CheckInterval || stop.IsCancellationRequested) continue;
                lastCheck = Stopwatch.GetTimestamp();
                if (_microphone is null || _microphone.DeviceId != source.DefaultDeviceId
                    || Stopwatch.GetElapsedTime(_lastAudio) > LongestSilence)
                {
                    Open();
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
        finally
        {
            Close();
        }
    }

    private void Open()
    {
        Close();
        // Audio of the old microphone can still arrive, and it goes to the old queue.
        var audio = _audio = NewQueue();
        OnOpen();
        _lastAudio = Stopwatch.GetTimestamp();
        try
        {
            _microphone = source.Open(samples => audio.TryAdd(samples));
        }
        catch (Exception error)
        {
            // Run() tries again.
            OnWaiting(error is MicrophoneDeniedException);
            return;
        }
        OnListening(_microphone.DeviceName);
    }

    /// <summary>Lets go of the microphone. Only call it on the thread that calls <see cref="Run"/>.</summary>
    public void Close()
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
}
