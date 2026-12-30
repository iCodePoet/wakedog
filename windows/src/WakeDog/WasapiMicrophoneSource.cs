using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace WakeDog;

/// <summary>The default microphone from the Windows sound settings.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WasapiMicrophoneSource : IMicrophoneSource
{
    private const int AccessDenied = unchecked((int)0x80070005);

    public string? DefaultDeviceId
    {
        get
        {
            using var devices = new MMDeviceEnumerator();
            if (!devices.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Console, out var device)) return null;
            using (device) return device.ID;
        }
    }

    public IMicrophone Open(Action<short[]> onSamples)
    {
        try
        {
            return new Microphone(onSamples);
        }
        catch (Exception error) when (error.HResult == AccessDenied)
        {
            throw new MicrophoneDeniedException(error);
        }
    }

    private sealed class Microphone : IMicrophone
    {
        private readonly MMDevice _device;
        private readonly WasapiRecorder _recorder;

        public string DeviceId { get; }
        public string DeviceName { get; }

        public Microphone(Action<short[]> onSamples)
        {
            using var devices = new MMDeviceEnumerator();
            _device = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            try
            {
                DeviceId = _device.ID;
                DeviceName = _device.FriendlyName;
                // Windows converts whatever the microphone delivers to this format.
                _recorder = new WasapiRecorderBuilder()
                    .WithDevice(_device)
                    .WithFormat(new WaveFormat(WakeWordEngine.SampleRate, 16, 1))
                    .Build();
                _recorder.DataAvailable += (bytes, flags, _, _) =>
                {
                    var samples = MemoryMarshal.Cast<byte, short>(bytes).ToArray();
                    // Windows does not promise that the buffer is empty when it reports silence.
                    if (flags.HasFlag(AudioClientBufferFlags.Silent)) Array.Clear(samples);
                    onSamples(samples);
                };
                _recorder.StartRecording();
            }
            catch
            {
                _recorder?.Dispose();
                _device.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            _recorder.Dispose();
            _device.Dispose();
        }
    }
}
