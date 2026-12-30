using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace WakeDog;

public sealed partial class MainWindow : Window
{
    private readonly AppModel _model;

    /// <summary>Whether the desktop shows the WakeDog icon. Without it, there would be no way back to a hidden window.</summary>
    internal bool HasTray
    {
        get;
        set
        {
            field = value;
            TrayHint.IsVisible = value;
            NoTrayHint.IsVisible = !value;
        }
    }

    /// <summary>The user closed the window, but WakeDog keeps listening.</summary>
    internal event Action? HiddenWhileListening;

    /// <summary>The user closed the window, and that ends WakeDog.</summary>
    internal event Action? Quit;

    internal MainWindow(AppModel model)
    {
        _model = model;
        DataContext = model;
        InitializeComponent();
        HasTray = false;
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        LanguageBox.AddHandler(PointerWheelChangedEvent, OnLanguageWheel, RoutingStrategies.Tunnel);
    }

    /// <summary>Shows the window, also when it was hidden or minimized.</summary>
    internal void Open()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return;
        if (!HasTray)
        {
            Quit?.Invoke();
            return;
        }
        e.Cancel = true;
        Hide();
        if (_model.IsRunning) HiddenWhileListening?.Invoke();
    }

    private void OnStart(object? sender, RoutedEventArgs e) => _model.Start();

    private void OnStop(object? sender, RoutedEventArgs e) => _model.Stop();

    private void OnCloseMessage(object? sender, RoutedEventArgs e) => _model.Message = null;

    private async void OnDownload(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: AvailableItem item }) return;
        var license = new LicenseWindow(item.Word, _model.Catalog.Common, includesCommon: _model.NeedsDownload);
        if (await license.ShowDialog<bool>(this)) await _model.DownloadAsync(item);
    }

    private async void OnShowShared(object? sender, RoutedEventArgs e) => await _model.LoadSharedAsync();

    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: WordItem item }) _model.Delete(item);
    }

    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            FileTypeFilter = [new FilePickerFileType(Text.Get("import_filter")) { Patterns = ["*.onnx"] }],
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) await _model.ImportAsync(path);
    }

    /// <summary>Scrolls the page. Without this, the wheel would change the language after the user chose one.</summary>
    private void OnLanguageWheel(object? sender, PointerWheelEventArgs e)
    {
        if (LanguageBox.IsDropDownOpen) return;
        e.Handled = true;
        if (e.Delta.Y > 0) Page.LineUp();
        else if (e.Delta.Y < 0) Page.LineDown();
    }

    private static string? DroppedModel(DragEventArgs e) => e.DataTransfer.TryGetFiles()?
        .Select(file => file.TryGetLocalPath())
        .FirstOrDefault(path => path?.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase) == true);

    private static void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = DroppedModel(e) is null ? DragDropEffects.None : DragDropEffects.Copy;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (DroppedModel(e) is { } path) await _model.ImportAsync(path);
    }
}
