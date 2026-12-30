using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using WakeDog.Audio;

namespace WakeDog;

public sealed class App : Application
{
    private readonly string _folder = "";
    private readonly SingleInstance? _instance;
    private AppModel? _model;
    private MainWindow? _window;
    private TrayIcon? _tray;
    private Desktop? _desktop;

    public App()
    {
    }

    internal App(string folder, SingleInstance instance)
    {
        _folder = folder;
        _instance = instance;
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override async void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        // The tests have no desktop lifetime and open the windows themselves.
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;

        var microphones = new LinuxMicrophoneSource();
        try
        {
            _model = new AppModel(_folder, microphones, action => Dispatcher.UIThread.Post(action));
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(Text.Get("start_failed", error.Message));
            // The lifetime cannot be ended before it runs.
            Dispatcher.UIThread.Post(() => desktop.Shutdown(1));
            return;
        }
        _window = new MainWindow(_model);
        _tray = new TrayIcon(_model, open: OpenWindow, quit: () => desktop.Shutdown());
        _window.HiddenWhileListening += ShowStillListening;
        _window.Quit += () => desktop.Shutdown();
        _model.Detected += detection =>
            _desktop?.Notify(Text.Get("detected", detection.DisplayName), Text.Get("score", detection.Score));
        desktop.Exit += (_, _) =>
        {
            _tray.Dispose();
            _model.Dispose();
            microphones.Dispose();
            _desktop?.Dispose();
        };
        _window.Show();
        _instance?.ListenForOpen(() => Dispatcher.UIThread.Post(OpenWindow));

        _desktop = await Desktop.ConnectAsync(onClick: OpenWindow);
        _window.HasTray = _desktop is not null && await _desktop.HasTrayAsync();
    }

    private async void OpenWindow()
    {
        if (_window is null) return;
        _window.Open();
        if (_desktop is not null) _window.HasTray = await _desktop.HasTrayAsync();
    }

    private bool _explained;

    /// <summary>Says once that closing the window does not stop WakeDog.</summary>
    private void ShowStillListening()
    {
        if (_explained) return;
        _explained = true;
        _desktop?.Notify(Text.Get("still_listening"), Text.Get("still_listening_hint_linux"));
    }
}
