using System.Diagnostics;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Navigation;

namespace WakeDog;

/// <summary>Shows a model's license before it is downloaded. The dialog's result is true when the user accepts.</summary>
public partial class LicenseWindow : Window
{
    internal LicenseWindow(ModelManifest word, CommonModels common, bool includesCommon)
    {
        InitializeComponent();
        var license = word.License ?? common.License;
        Heading.Text = Text.Get("license_title", word.DisplayName);
        LicenseName.Text = $"{license.Name} ({license.Id})";
        NonCommercial.Visibility = license.NonCommercial ? Visibility.Visible : Visibility.Collapsed;
        Tested.Text = word.Quality is { } quality ? AppModel.Describe(word, quality) : "";
        Tested.Visibility = word.Quality is null ? Visibility.Collapsed : Visibility.Visible;
        Attribution.Text = Text.Get("license_attribution", word.Attribution ?? common.Attribution);
        Common.Text = Text.Get("license_common", common.Attribution);
        Common.Visibility = includesCommon ? Visibility.Visible : Visibility.Collapsed;
        SetAddress(LicenseLink, license.Url);
        SetAddress(SourceLink, word.Source ?? common.Source);
    }

    /// <summary>Only web addresses, because Windows would also start programs.</summary>
    private static void SetAddress(Hyperlink link, string? address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps) link.NavigateUri = url;
        else link.IsEnabled = false;
    }

    private void OnAccept(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        e.Handled = true;
    }
}
