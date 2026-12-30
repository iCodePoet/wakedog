using Avalonia.Controls;
using Avalonia.Interactivity;

namespace WakeDog;

/// <summary>Shows a model's license before it is downloaded. The dialog's result is true when the user accepts.</summary>
public sealed partial class LicenseWindow : Window
{
    internal LicenseWindow(ModelManifest word)
    {
        InitializeComponent();
        var license = word.License!; // Every word that can be downloaded has one.
        Heading.Text = Text.Get("license_title", word.DisplayName);
        LicenseName.Text = $"{license.Name} ({license.Id})";
        NonCommercial.IsVisible = license.NonCommercial;
        Tested.Text = word.Quality is { } quality ? AppModel.Describe(word, quality) : "";
        Tested.IsVisible = word.Quality is not null;
        Attribution.Text = Text.Get("license_attribution", word.Attribution!);
        SetAddress(LicenseLink, license.Url);
        SetAddress(SourceLink, word.Source);
    }

    /// <summary>Only web addresses, because the desktop would also open files.</summary>
    private static void SetAddress(HyperlinkButton link, string? address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps) link.NavigateUri = url;
        else link.IsEnabled = false;
    }

    private void OnAccept(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
