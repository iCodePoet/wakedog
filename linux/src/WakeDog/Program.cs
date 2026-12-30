using Avalonia;
using Avalonia.Controls;
using WakeDog.Audio;

namespace WakeDog;

internal static class Program
{
    /// <summary>Models and settings, usually in ~/.local/share/wakedog.</summary>
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "wakedog");

    private static CommandSystem Linux => new(
        TryTakeFolder: () => SingleInstance.TryTake(Folder),
        OpenMicrophones: () => new LinuxMicrophoneSource(),
        MicrophoneDenied: Text.Get("microphone_needed_linux"),
        Output: 1);

    [STAThread]
    private static int Main(string[] arguments)
    {
        SystemLanguage.Use();
        LanguageChoice.Load(Folder);
        return arguments.Length > 0 ? new Commands(Folder, Linux).Run(arguments) : OpenWindow();
    }

    private static int OpenWindow()
    {
        // Desktops that use Wayland set this too, because they also run programs for X11.
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
        {
            Console.Error.WriteLine(Text.Get("cli_no_display"));
            return 1;
        }
        using var instance = SingleInstance.TryTake(Folder);
        if (instance is null)
        {
            // WakeDog is already running, maybe only in the panel. Show that one.
            if (SingleInstance.AskToOpen(Folder)) return 0;
            Console.Error.WriteLine(Text.Get("cli_in_use"));
            return 1;
        }
        return AppBuilder.Configure(() => new App(Folder, instance))
            .UseX11().UseSkia().UseHarfBuzz()
            .StartWithClassicDesktopLifetime([], ShutdownMode.OnExplicitShutdown);
    }
}
