using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace WakeDog;

/// <summary>The dog in the desktop's panel. It wakes up while WakeDog listens. Not every desktop has a place for it.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly AppModel _model;
    private readonly WindowIcon _listening = Load("listening.png");
    private readonly WindowIcon _idle = Load("idle.png");
    private readonly NativeMenuItem _status = new() { IsEnabled = false };
    private readonly NativeMenuItem _start = new(Text.Get("start"));
    private readonly NativeMenuItem _stop = new(Text.Get("stop"));
    private readonly Avalonia.Controls.TrayIcon _icon;

    public TrayIcon(AppModel model, Action open, Action quit)
    {
        _model = model;
        _start.Click += (_, _) => model.Start();
        _stop.Click += (_, _) => model.Stop();
        var openItem = new NativeMenuItem(Text.Get("open"));
        openItem.Click += (_, _) => open();
        var quitItem = new NativeMenuItem(Text.Get("quit"));
        quitItem.Click += (_, _) => quit();
        _icon = new Avalonia.Controls.TrayIcon
        {
            Menu = new NativeMenu { Items = { _status, _start, _stop, new NativeMenuItemSeparator(), openItem, quitItem } },
        };
        _icon.Clicked += (_, _) => open();
        Refresh();
        // Avalonia only shows icons that belong to the application.
        Avalonia.Controls.TrayIcon.SetIcons(Application.Current!, [_icon]);
        model.PropertyChanged += OnModelChanged;
    }

    private static WindowIcon Load(string name) => new(AssetLoader.Open(new Uri($"avares://wakedog/Assets/{name}")));

    private void OnModelChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName is nameof(AppModel.Phase) or nameof(AppModel.CanStart)) Refresh();
    }

    private void Refresh()
    {
        _icon.Icon = _model.IsListening ? _listening : _idle;
        _icon.ToolTipText = $"WakeDog · {_model.PhaseTitle}";
        _status.Header = _model.PhaseTitle;
        _start.IsVisible = _model.IsStopped;
        _start.IsEnabled = _model.CanStart;
        _stop.IsVisible = _model.IsRunning;
    }

    public void Dispose()
    {
        _model.PropertyChanged -= OnModelChanged;
        Avalonia.Controls.TrayIcon.SetIcons(Application.Current!, null);
    }
}
