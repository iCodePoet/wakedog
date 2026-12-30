using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace WakeDog;

public partial class MainWindow : Window
{
    private readonly AppModel _model;

    /// <summary>Whether closing only hides the window. WakeDog then stays in the notification area.</summary>
    internal bool StaysOpen { get; set; } = true;

    /// <summary>The user closed the window, but WakeDog keeps listening.</summary>
    internal event Action? HiddenWhileListening;

    internal MainWindow(AppModel model)
    {
        _model = model;
        DataContext = model;
        InitializeComponent();
        // On a small or strongly scaled display, the title bar would be outside the screen.
        Height = Math.Clamp(SystemParameters.WorkArea.Height, MinHeight, Height);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!StaysOpen) return;
        e.Cancel = true;
        Hide();
        if (_model.IsRunning) HiddenWhileListening?.Invoke();
    }

    private void OnStart(object sender, RoutedEventArgs e) => _model.Start();

    private void OnStop(object sender, RoutedEventArgs e) => _model.Stop();

    private void OnCloseMessage(object sender, RoutedEventArgs e) => _model.Message = null;

    private void OnOpenMicrophoneSettings(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("ms-settings:privacy-microphone") { UseShellExecute = true })?.Dispose();

    private async void OnDownload(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: AvailableItem item }) return;
        var license = new LicenseWindow(item.Word, _model.Catalog.Common, includesCommon: _model.NeedsDownload) { Owner = this };
        if (license.ShowDialog() == true) await _model.DownloadAsync(item);
    }

    private async void OnShowShared(object sender, RoutedEventArgs e) => await _model.LoadSharedAsync();

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: WordItem item }) return;
        var answer = MessageBox.Show(
            this, item.DeleteQuestion, "WakeDog", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes) _model.Delete(item);
    }

    private async void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = $"{Text.Get("import_filter")} (*.onnx)|*.onnx" };
        if (dialog.ShowDialog(this) == true) await _model.ImportAsync(dialog.FileName);
    }

    /// <summary>Scrolls the page. Without this, the wheel would change the language after the user chose one.</summary>
    private void OnLanguageWheel(object sender, MouseWheelEventArgs e)
    {
        if (LanguageBox.IsDropDownOpen) return;
        e.Handled = true;
        ((UIElement)LanguageBox.Parent).RaiseEvent(
            new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }

    private static string? DroppedModel(DragEventArgs e) => (e.Data.GetData(DataFormats.FileDrop) as string[])?
        .FirstOrDefault(path => path.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase));

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Effects = DroppedModel(e) is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }

    protected override async void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        e.Handled = true;
        if (DroppedModel(e) is { } path) await _model.ImportAsync(path);
    }
}
