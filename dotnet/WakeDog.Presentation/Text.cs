using System.Globalization;
using System.Reflection;
using System.Resources;

namespace WakeDog;

/// <summary>
/// The app's texts: Strings.resx in English and a Strings.*.resx for every other language. They are in the
/// language of the system, or in the one that the user chose.
/// </summary>
public static class Text
{
    private static readonly ResourceManager Strings = new("WakeDog.Strings", typeof(Text).Assembly);
    private static CultureInfo? _chosen;

    /// <summary>The codes of all languages that the texts are in, such as "ko". The project file lists the translations.</summary>
    public static IReadOnlyList<string> Languages { get; } =
    [
        "en",
        .. typeof(Text).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(entry => entry.Key.StartsWith("Strings.", StringComparison.Ordinal))
            .Select(entry => entry.Key["Strings.".Length..]).Order(StringComparer.Ordinal),
    ];

    /// <summary>The code of the language that the user chose, or null to use the system's.</summary>
    public static string? Language
    {
        get => _chosen?.Name;
        set
        {
            _chosen = value is null ? null : CultureInfo.GetCultureInfo(value);
            TextSource.Current.Refresh();
        }
    }

    /// <summary>How numbers and times look. The region's own way, unless that belongs to another language than the one chosen.</summary>
    public static CultureInfo Format =>
        _chosen is null || _chosen.TwoLetterISOLanguageName == CultureInfo.CurrentCulture.TwoLetterISOLanguageName
            ? CultureInfo.CurrentCulture
            : _chosen;

    public static string Get(string key) => Strings.GetString(key, _chosen) ?? key;

    public static string Get(string key, params object?[] values) => string.Format(Format, Get(key), values);

    /// <summary>What a language calls itself.</summary>
    public static string LanguageName(string language) =>
        Strings.GetString("language_name", CultureInfo.GetCultureInfo(language)) ?? language;
}

/// <summary>Lets a window bind to a text, so that it changes with the language.</summary>
public sealed class TextSource : Observable
{
    public static TextSource Current { get; } = new();

    public string this[string key] => Text.Get(key);

    internal void Refresh() => Changed("Item[]");
}
