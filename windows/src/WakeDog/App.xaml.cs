using System.IO;
using System.Windows;

namespace WakeDog;

public partial class App : Application
{
    private const string InstanceName = "WakeDog.SingleInstance";

    private Mutex? _instance;
    private EventWaitHandle? _openRequest;
    private AppModel? _model;
    private MainWindow? _window;
    private TrayIcon? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instance = new Mutex(initiallyOwned: true, InstanceName, out var isFirst);
        _openRequest = new EventWaitHandle(false, EventResetMode.AutoReset, $"{InstanceName}.Open");
        if (!isFirst)
        {
            // WakeDog is already running, maybe only in the notification area. Show that one.
            _openRequest.Set();
            Shutdown();
            return;
        }
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WakeDog");
        try
        {
            _model = new AppModel(folder, new WasapiMicrophoneSource(), action => Dispatcher.BeginInvoke(action));
        }
        catch (Exception error)
        {
            MessageBox.Show(Text.Get("start_failed", error.Message), "WakeDog", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        _window = new MainWindow(_model);
        _tray = new TrayIcon(_model, open: OpenWindow, quit: Quit);
        _window.HiddenWhileListening += _tray.ShowStillListening;
        ThreadPool.RegisterWaitForSingleObject(
            _openRequest, (_, _) => Dispatcher.BeginInvoke(OpenWindow), null, Timeout.Infinite, executeOnlyOnce: false);
        OpenWindow();
    }

    private void OpenWindow()
    {
        if (_window is null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void Quit()
    {
        _window?.StaysOpen = false;
        Shutdown();
    }

    /// <summary>The user signs out or turns the computer off.</summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        _window?.StaysOpen = false;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _model?.Dispose();
        base.OnExit(e);
    }
}
