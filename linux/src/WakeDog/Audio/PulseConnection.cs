using System.Runtime.InteropServices;

namespace WakeDog.Audio;

/// <summary>
/// A connection to PulseAudio, or to PipeWire, which takes its place on newer systems and speaks the same protocol.
/// libpulse runs its callbacks on a thread of its own, and everything else has to hold its lock.
/// </summary>
internal sealed unsafe partial class PulseConnection : IDisposable
{
    private const string Library = "libpulse.so.0";

    private const int ContextReady = 4, ContextFailed = 5;
    private const int StreamReady = 2, StreamFailed = 3;
    private const int OperationRunning = 0;
    private const int FormatS16Le = 3;
    private const int AdjustLatency = 0x2000;

    // The library keeps pointers to these, so they must not be collected.
    private readonly NotifyCallback _wake;
    private readonly ServerInfoCallback _onServerInfo;
    private readonly SourceInfoCallback _onSourceInfo;
    private readonly ReadCallback _onRead;

    private readonly nint _loop;
    private readonly nint _context;
    private nint _stream;
    private Action<short[]>? _onSamples;
    private string? _answer;

    /// <exception cref="IOException">No sound server answers.</exception>
    /// <exception cref="DllNotFoundException">libpulse is not installed.</exception>
    public PulseConnection()
    {
        _wake = (_, _) => pa_threaded_mainloop_signal(_loop, 0);
        _onServerInfo = (_, info, _) =>
        {
            if (info != null) _answer = Marshal.PtrToStringUTF8(info->DefaultSourceName);
            pa_threaded_mainloop_signal(_loop, 0);
        };
        _onSourceInfo = (_, info, _, _) =>
        {
            if (info != null) _answer = Marshal.PtrToStringUTF8(info->Description);
            pa_threaded_mainloop_signal(_loop, 0);
        };
        _onRead = (stream, _, _) => Read(stream);

        _loop = pa_threaded_mainloop_new();
        if (_loop == 0) throw new IOException("Cannot start the PulseAudio client");
        _context = pa_context_new(pa_threaded_mainloop_get_api(_loop), "WakeDog");
        pa_context_set_state_callback(_context, _wake, 0);
        if (pa_context_connect(_context, null, 0, 0) < 0 || pa_threaded_mainloop_start(_loop) < 0)
        {
            Dispose();
            throw new IOException("Cannot reach PulseAudio");
        }
        try
        {
            Locked(() =>
            {
                while (pa_context_get_state(_context) is not ContextReady and var state)
                {
                    if (state >= ContextFailed) throw Error("Cannot reach PulseAudio");
                    pa_threaded_mainloop_wait(_loop);
                }
                return true;
            });
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public bool IsConnected => Locked(() => pa_context_get_state(_context) == ContextReady);

    /// <summary>The name of the microphone in the sound settings, or null when there is none.</summary>
    public string? DefaultSource()
    {
        var name = Locked(() => Ask(pa_context_get_server_info(_context, _onServerInfo, 0)));
        // Without a microphone, the default is a "monitor", which hears what the speakers play, or a placeholder.
        return string.IsNullOrEmpty(name) || name.EndsWith(".monitor") || name.StartsWith('@') ? null : name;
    }

    /// <summary>Records from the default microphone until this is disposed, and returns the microphone's description.</summary>
    /// <param name="onSamples">Called on the library's thread with 16 kHz mono audio.</param>
    public string Record(Action<short[]> onSamples) => Locked(() =>
    {
        _onSamples = onSamples;
        // The sound server converts whatever the microphone delivers to this format.
        var format = new SampleSpec { Format = FormatS16Le, Rate = WakeWordEngine.SampleRate, Channels = 1 };
        _stream = pa_stream_new(_context, "Wake words", &format, 0);
        if (_stream == 0) throw Error("Cannot record");
        pa_stream_set_state_callback(_stream, _wake, 0);
        pa_stream_set_read_callback(_stream, _onRead, 0);
        var buffer = new BufferAttributes
        {
            MaxLength = uint.MaxValue, TargetLength = uint.MaxValue, Prebuffer = uint.MaxValue, MinimumRequest = uint.MaxValue,
            FragmentSize = WakeWordEngine.ChunkSamples * sizeof(short) / 2,
        };
        // Without a device name, the user can move the recording to another microphone in the sound settings.
        if (pa_stream_connect_record(_stream, null, &buffer, AdjustLatency) < 0) throw Error("Cannot record");
        while (pa_stream_get_state(_stream) is not StreamReady and var state)
        {
            if (state >= StreamFailed) throw Error("Cannot record");
            pa_threaded_mainloop_wait(_loop);
        }
        var name = Marshal.PtrToStringUTF8(pa_stream_get_device_name(_stream)) ?? "";
        return Ask(pa_context_get_source_info_by_name(_context, name, _onSourceInfo, 0)) ?? name;
    });

    private void Read(nint stream)
    {
        while ((nint)pa_stream_readable_size(stream) > 0)
        {
            if (pa_stream_peek(stream, out var data, out var bytes) < 0 || bytes == 0) return;
            // Without data, this is a gap in the recording.
            var samples = data == 0 ? new short[bytes / sizeof(short)] : new ReadOnlySpan<short>((void*)data, (int)bytes / sizeof(short)).ToArray();
            pa_stream_drop(stream);
            _onSamples?.Invoke(samples);
        }
    }

    /// <summary>Waits until a question is answered. Call it with the lock.</summary>
    private string? Ask(nint operation)
    {
        if (operation == 0) throw Error("PulseAudio does not answer");
        _answer = null;
        // When the connection breaks, the library cancels the question and the state callback wakes this up.
        while (pa_operation_get_state(operation) == OperationRunning) pa_threaded_mainloop_wait(_loop);
        pa_operation_unref(operation);
        return _answer;
    }

    private T Locked<T>(Func<T> function)
    {
        pa_threaded_mainloop_lock(_loop);
        try
        {
            return function();
        }
        finally
        {
            pa_threaded_mainloop_unlock(_loop);
        }
    }

    private IOException Error(string what) =>
        new($"{what}: {Marshal.PtrToStringUTF8(pa_strerror(pa_context_errno(_context)))}");

    /// <summary>Waits for a callback that is running, and none is called after it.</summary>
    public void Dispose()
    {
        pa_threaded_mainloop_stop(_loop);
        if (_stream != 0)
        {
            pa_stream_disconnect(_stream);
            pa_stream_unref(_stream);
        }
        pa_context_disconnect(_context);
        pa_context_unref(_context);
        pa_threaded_mainloop_free(_loop);
        GC.KeepAlive(this);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SampleSpec
    {
        public int Format;
        public uint Rate;
        public byte Channels;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BufferAttributes
    {
        public uint MaxLength, TargetLength, Prebuffer, MinimumRequest, FragmentSize;
    }

    /// <summary>The start of pa_server_info.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ServerInfo
    {
        public nint UserName, HostName, ServerVersion, ServerName;
        public SampleSpec SampleSpec;
        public nint DefaultSinkName, DefaultSourceName;
    }

    /// <summary>The start of pa_source_info.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct SourceInfo
    {
        public nint Name;
        public uint Index;
        public nint Description;
    }

    private delegate void NotifyCallback(nint sender, nint data);
    private delegate void ServerInfoCallback(nint context, ServerInfo* info, nint data);
    private delegate void SourceInfoCallback(nint context, SourceInfo* info, int end, nint data);
    private delegate void ReadCallback(nint stream, nuint bytes, nint data);

    [LibraryImport(Library)] private static partial nint pa_threaded_mainloop_new();
    [LibraryImport(Library)] private static partial void pa_threaded_mainloop_free(nint loop);
    [LibraryImport(Library)] private static partial int pa_threaded_mainloop_start(nint loop);
    [LibraryImport(Library)] private static partial void pa_threaded_mainloop_stop(nint loop);
    [LibraryImport(Library)] private static partial void pa_threaded_mainloop_lock(nint loop);
    [LibraryImport(Library)] private static partial void pa_threaded_mainloop_unlock(nint loop);
    [LibraryImport(Library)] private static partial void pa_threaded_mainloop_wait(nint loop);
    [LibraryImport(Library)] private static partial void pa_threaded_mainloop_signal(nint loop, int waitForAccept);
    [LibraryImport(Library)] private static partial nint pa_threaded_mainloop_get_api(nint loop);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint pa_context_new(nint api, string name);
    [LibraryImport(Library)] private static partial void pa_context_unref(nint context);
    [LibraryImport(Library)] private static partial void pa_context_set_state_callback(nint context, NotifyCallback callback, nint data);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int pa_context_connect(nint context, string? server, int flags, nint spawn);
    [LibraryImport(Library)] private static partial void pa_context_disconnect(nint context);
    [LibraryImport(Library)] private static partial int pa_context_get_state(nint context);
    [LibraryImport(Library)] private static partial int pa_context_errno(nint context);
    [LibraryImport(Library)] private static partial nint pa_strerror(int error);
    [LibraryImport(Library)] private static partial nint pa_context_get_server_info(nint context, ServerInfoCallback callback, nint data);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint pa_context_get_source_info_by_name(nint context, string name, SourceInfoCallback callback, nint data);
    [LibraryImport(Library)] private static partial int pa_operation_get_state(nint operation);
    [LibraryImport(Library)] private static partial void pa_operation_unref(nint operation);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint pa_stream_new(nint context, string name, SampleSpec* format, nint map);
    [LibraryImport(Library)] private static partial void pa_stream_unref(nint stream);
    [LibraryImport(Library)] private static partial void pa_stream_set_state_callback(nint stream, NotifyCallback callback, nint data);
    [LibraryImport(Library)] private static partial void pa_stream_set_read_callback(nint stream, ReadCallback callback, nint data);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int pa_stream_connect_record(nint stream, string? device, BufferAttributes* buffer, int flags);
    [LibraryImport(Library)] private static partial int pa_stream_disconnect(nint stream);
    [LibraryImport(Library)] private static partial int pa_stream_get_state(nint stream);
    [LibraryImport(Library)] private static partial nint pa_stream_get_device_name(nint stream);
    [LibraryImport(Library)] private static partial nuint pa_stream_readable_size(nint stream);
    [LibraryImport(Library)] private static partial int pa_stream_peek(nint stream, out nint data, out nuint bytes);
    [LibraryImport(Library)] private static partial int pa_stream_drop(nint stream);
}
