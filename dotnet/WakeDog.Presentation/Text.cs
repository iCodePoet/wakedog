using System.Globalization;
using System.Resources;

namespace WakeDog;

/// <summary>The app's texts from Strings.resx, or Strings.ko.resx when the system is in Korean.</summary>
public static class Text
{
    private static readonly ResourceManager Strings = new("WakeDog.Strings", typeof(Text).Assembly);

    public static string Get(string key) => Strings.GetString(key) ?? key;

    public static string Get(string key, params object?[] values) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), values);
}
