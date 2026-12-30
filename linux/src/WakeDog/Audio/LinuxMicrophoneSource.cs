namespace WakeDog.Audio;

/// <summary>The default microphone of the sound server, or of ALSA on computers without one.</summary>
internal sealed class LinuxMicrophoneSource : IMicrophoneSource, IDisposable
{
    private readonly Lock _lock = new();

    /// <summary>Only for questions. Each open microphone has its own.</summary>
    private PulseConnection? _pulse;

    public string? DefaultDeviceId
    {
        get
        {
            lock (_lock)
            {
                // When a sound server starts later, for example while the user signs in, this changes and it is used.
                if (!Connect()) return "default";
                try
                {
                    return _pulse!.DefaultSource();
                }
                catch (IOException)
                {
                    return null;
                }
            }
        }
    }

    private bool Connect()
    {
        if (_pulse?.IsConnected == true) return true;
        _pulse?.Dispose();
        _pulse = null;
        try
        {
            _pulse = new PulseConnection();
            return true;
        }
        catch (Exception error) when (error is IOException or DllNotFoundException)
        {
            return false;
        }
    }

    public IMicrophone Open(Action<short[]> onSamples)
    {
        string? id;
        lock (_lock)
        {
            if (!Connect()) return new AlsaMicrophone(onSamples);
            id = _pulse!.DefaultSource();
        }
        return new PulseMicrophone(id ?? throw new IOException("No microphone"), onSamples);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _pulse?.Dispose();
            _pulse = null;
        }
    }

    private sealed class PulseMicrophone : IMicrophone
    {
        private readonly PulseConnection _connection = new();

        public string DeviceId { get; }
        public string DeviceName { get; }

        public PulseMicrophone(string id, Action<short[]> onSamples)
        {
            DeviceId = id;
            try
            {
                DeviceName = _connection.Record(onSamples);
            }
            catch
            {
                _connection.Dispose();
                throw;
            }
        }

        public void Dispose() => _connection.Dispose();
    }
}
