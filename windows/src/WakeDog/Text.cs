using System.Globalization;
using System.Resources;
using System.Windows.Markup;

namespace WakeDog;

/// <summary>The app's texts from Strings.resx, or Strings.ko.resx when Windows is in Korean.</summary>
internal static class Text
{
    private static readonly ResourceManager Strings = new("WakeDog.Strings", typeof(Text).Assembly);

    public static string Get(string key) => Strings.GetString(key) ?? key;

    public static string Get(string key, params object?[] values) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), values);
}

/// <summary>A text in XAML: <c>{local:Tr start}</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
internal sealed class TrExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) => Text.Get(key);
}
