using System.Runtime.InteropServices;

namespace WakeDog.Audio;

/// <summary>The default microphone of ALSA, the sound system of the Linux kernel. For computers without a sound server.</summary>
internal sealed unsafe partial class AlsaMicrophone : IMicrophone
{
    private const string Library = "libasound.so.2";
    private const string Device = "default";

    private const int Capture = 1;
    private const int FormatS16Le = 2;
    private const int Interleaved = 3;
    private const uint LatencyMicroseconds = 200_000;
    private const int PacketSamples = WakeWordEngine.ChunkSamples / 2;
    private const int PermissionDenied = -13;

    private readonly nint _device;
    private readonly Thread _thread;
    private volatile bool _stop;

    public string DeviceId => Device;
    public string DeviceName => "ALSA default";

    static AlsaMicrophone() => snd_lib_error_set_handler(&IgnoreMessage);

    /// <summary>The library would print its messages to the terminal. The error codes say enough.</summary>
    [UnmanagedCallersOnly]
    private static void IgnoreMessage(nint file, int line, nint function, int error, nint format)
    {
    }

    /// <exception cref="MicrophoneDeniedException">The user may not use the sound devices.</exception>
    /// <exception cref="IOException">There is no microphone, or another program uses it.</exception>
    /// <exception cref="DllNotFoundException">libasound is not installed.</exception>
    public AlsaMicrophone(Action<short[]> onSamples)
    {
        var error = snd_pcm_open(out _device, Device, Capture, 0);
        if (error == PermissionDenied) throw new MicrophoneDeniedException(Error(error));
        if (error < 0) throw Error(error);
        // ALSA converts whatever the microphone delivers to this format.
        error = snd_pcm_set_params(_device, FormatS16Le, Interleaved, 1, WakeWordEngine.SampleRate, 1, LatencyMicroseconds);
        if (error >= 0) error = snd_pcm_start(_device);
        if (error < 0)
        {
            snd_pcm_close(_device);
            throw Error(error);
        }
        _thread = new Thread(() => Read(onSamples)) { IsBackground = true, Name = "WakeDog microphone" };
        _thread.Start();
    }

    private static IOException Error(int error) => new(Marshal.PtrToStringUTF8(snd_strerror(error)));

    private void Read(Action<short[]> onSamples)
    {
        var buffer = new short[PacketSamples];
        while (!_stop)
        {
            var count = snd_pcm_wait(_device, 100);
            if (count == 0) continue;
            if (count > 0)
            {
                fixed (short* target = buffer) count = (int)snd_pcm_readi(_device, target, PacketSamples);
            }
            if (count > 0) onSamples(buffer[..count]);
            // After an unplugged microphone, no more audio arrives and the session opens it again.
            else if (snd_pcm_recover(_device, count, 1) < 0 || snd_pcm_start(_device) < 0) return;
        }
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join();
        snd_pcm_close(_device);
    }

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int snd_pcm_open(out nint device, string name, int stream, int mode);
    [LibraryImport(Library)] private static partial int snd_pcm_close(nint device);
    [LibraryImport(Library)]
    private static partial int snd_pcm_set_params(nint device, int format, int access, uint channels, uint rate, int resample, uint latency);
    [LibraryImport(Library)] private static partial int snd_pcm_start(nint device);
    [LibraryImport(Library)] private static partial int snd_pcm_wait(nint device, int milliseconds);
    [LibraryImport(Library)] private static partial nint snd_pcm_readi(nint device, short* buffer, nuint frames);
    [LibraryImport(Library)] private static partial int snd_pcm_recover(nint device, int error, int silent);
    [LibraryImport(Library)] private static partial nint snd_strerror(int error);
    [LibraryImport(Library)] private static partial int snd_lib_error_set_handler(delegate* unmanaged<nint, int, nint, int, nint, void> handler);
}
