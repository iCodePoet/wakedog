using System.Net.Sockets;

namespace WakeDog;

/// <summary>
/// Makes sure that only one WakeDog at a time changes the models and settings in a folder.
/// The one that has the window can be asked to show it.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly FileStream _lock;
    private readonly string _socketPath;
    private Socket? _socket;

    private SingleInstance(FileStream file, string folder)
    {
        _lock = file;
        _socketPath = SocketPath(folder);
    }

    private static string SocketPath(string folder) => Path.Combine(folder, "open.socket");

    /// <summary>Returns null when another WakeDog has the folder. The system frees it also after a crash.</summary>
    public static SingleInstance? TryTake(string folder)
    {
        Directory.CreateDirectory(folder);
        try
        {
            return new SingleInstance(new FileStream(Path.Combine(folder, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None), folder);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Asks the WakeDog that has the folder to show its window. Returns false when it has none.</summary>
    public static bool AskToOpen(string folder)
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(SocketPath(folder)));
            return true;
        }
        catch (Exception error) when (error is SocketException or ArgumentException)
        {
            return false;
        }
    }

    /// <param name="open">Called on any thread when another WakeDog asks for the window.</param>
    public void ListenForOpen(Action open)
    {
        try
        {
            File.Delete(_socketPath);
            _socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _socket.Bind(new UnixDomainSocketEndPoint(_socketPath));
            _socket.Listen();
            _ = AcceptAsync(_socket, open);
        }
        catch (Exception error) when (error is SocketException or ArgumentException or IOException)
        {
            // Some file systems have no sockets. Everything else still works.
        }
    }

    private static async Task AcceptAsync(Socket socket, Action open)
    {
        try
        {
            while (true)
            {
                (await socket.AcceptAsync().ConfigureAwait(false)).Dispose();
                open();
            }
        }
        catch (Exception error) when (error is SocketException or ObjectDisposedException)
        {
        }
    }

    public void Dispose()
    {
        if (_socket is not null)
        {
            _socket.Dispose();
            File.Delete(_socketPath);
        }
        _lock.Dispose();
    }
}
