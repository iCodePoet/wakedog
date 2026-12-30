using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace WakeDog;

/// <summary>The dog in the notification area. It wakes up while WakeDog listens. Notifications come from it too.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly AppModel _model;
    private readonly Icon _listening = Load("WakeDog.ico");
    private readonly Icon _idle = Load("Idle.ico");
    private readonly ToolStripMenuItem _status = new() { Enabled = false };
    private readonly ToolStripMenuItem _start = new();
    private readonly ToolStripMenuItem _stop = new();
    private readonly ToolStripMenuItem _open = new();
    private readonly ToolStripMenuItem _quit = new();
    private readonly NotifyIcon _icon;
    private bool _explained;

    public TrayIcon(AppModel model, Action open, Action quit)
    {
        _model = model;
        _start.Click += (_, _) => model.Start();
        _stop.Click += (_, _) => model.Stop();
        _open.Click += (_, _) => open();
        _quit.Click += (_, _) => quit();
        var menu = new ContextMenuStrip();
        menu.Items.AddRange([_status, _start, _stop, new ToolStripSeparator(), _open, _quit]);
        _icon = new NotifyIcon { ContextMenuStrip = menu };
        _icon.MouseClick += (_, click) => { if (click.Button == MouseButtons.Left) open(); };
        _icon.BalloonTipClicked += (_, _) => open();
        Refresh();
        _icon.Visible = true;
        model.PropertyChanged += OnModelChanged;
        model.Detected += OnDetected;
    }

    private static Icon Load(string name)
    {
        using var file = typeof(TrayIcon).Assembly.GetManifestResourceStream(name)!;
        return new Icon(file, SystemInformation.SmallIconSize);
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs change)
    {
        // Without a name, everything changed, such as the language.
        if (change.PropertyName is null or nameof(AppModel.Phase) or nameof(AppModel.CanStart)) Refresh();
    }

    private void Refresh()
    {
        _icon.Icon = _model.IsListening ? _listening : _idle;
        _icon.Text = $"WakeDog · {_model.PhaseTitle}";
        _status.Text = _model.PhaseTitle;
        _start.Text = Text.Get("start");
        _stop.Text = Text.Get("stop");
        _open.Text = Text.Get("open");
        _quit.Text = Text.Get("quit");
        _start.Visible = _model.IsStopped;
        _start.Enabled = _model.CanStart;
        _stop.Visible = _model.IsRunning;
    }

    private void OnDetected(Detection detection) =>
        Show(Text.Get("detected", detection.DisplayName), Text.Get("score", detection.Score));

    /// <summary>Says once that closing the window does not stop WakeDog.</summary>
    public void ShowStillListening()
    {
        if (_explained) return;
        _explained = true;
        Show(Text.Get("still_listening"), Text.Get("still_listening_hint_windows"));
    }

    // Windows decides how long it stays, whatever the first value is.
    private void Show(string title, string text) => _icon.ShowBalloonTip(5000, title, text, ToolTipIcon.None);

    public void Dispose()
    {
        _model.PropertyChanged -= OnModelChanged;
        _model.Detected -= OnDetected;
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _listening.Dispose();
        _idle.Dispose();
    }
}
