using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WakeDog;

internal static class Program
{
    /// <summary>The window has a mutex of this name while it is open.</summary>
    public const string InstanceName = "WakeDog.SingleInstance";

    private const int ParentProcess = -1, StandardOutput = -11;

    /// <summary>Models and settings.</summary>
    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WakeDog");

    [STAThread]
    private static int Main(string[] arguments)
    {
        if (arguments.Length > 0) return RunCommand(arguments);
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

    /// <summary>
    /// Windows gives an app with a window no console, so this uses the one of the terminal it was started from.
    /// An output that goes to a file or another program works without that.
    /// </summary>
    private static int RunCommand(string[] arguments)
    {
        AttachConsole(ParentProcess);
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (IOException)
        {
            // There is no terminal.
        }
        LanguageChoice.Load(Folder);
        return new Commands(Folder, new CommandSystem(
            TryTakeFolder: TryTakeFolder,
            OpenMicrophones: () => new WasapiMicrophoneSource(),
            MicrophoneDenied: Text.Get("microphone_needed_windows"),
            Output: GetStdHandle(StandardOutput))).Run(arguments);
    }

    private static Mutex? TryTakeFolder()
    {
        var mutex = new Mutex(initiallyOwned: true, InstanceName, out var isFree);
        if (isFree) return mutex;
        mutex.Dispose();
        return null;
    }

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    [DllImport("kernel32.dll")]
    private static extern nint GetStdHandle(int which);
}
