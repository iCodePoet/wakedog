using System.Globalization;

namespace WakeDog;

internal static class SystemLanguage
{
    /// <summary>
    /// Uses the language of the system. .NET would do this itself, but only with the ICU library installed.
    /// </summary>
    public static void Use()
    {
        // The same order as in other programs.
        var locale = new[] { "LC_ALL", "LC_MESSAGES", "LANG" }.Select(Environment.GetEnvironmentVariable)
            .FirstOrDefault(value => !string.IsNullOrEmpty(value));
        if (Find(locale) is { } language)
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
    }

    /// <summary>The best of the app's languages for a locale such as "ko_KR.UTF-8", or null when it has none.</summary>
    internal static string? Find(string? locale)
    {
        var name = locale?.Split('.', '@')[0].Replace('_', '-');
        // A translation for one country, such as "pt-BR", comes before one for the whole language.
        return Text.Languages.OrderByDescending(language => language.Length).FirstOrDefault(language =>
            language.Equals(name, StringComparison.OrdinalIgnoreCase)
            || name?.StartsWith($"{language}-", StringComparison.OrdinalIgnoreCase) == true);
    }
}
