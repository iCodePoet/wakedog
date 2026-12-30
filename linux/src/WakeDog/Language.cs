using System.Globalization;

namespace WakeDog;

internal static class Language
{
    /// <summary>
    /// Uses the language of the system. .NET would do this itself, but only with the ICU library installed.
    /// </summary>
    public static void UseSystemLanguage()
    {
        // The same order as in other programs.
        var locale = new[] { "LC_ALL", "LC_MESSAGES", "LANG" }.Select(Environment.GetEnvironmentVariable)
            .FirstOrDefault(value => !string.IsNullOrEmpty(value));
        if (locale?.StartsWith("ko", StringComparison.Ordinal) == true)
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ko");
    }
}
