namespace WakeDog;

/// <summary>Keeps the chosen language in the file "language" in WakeDog's folder. Without the file, it is the system's.</summary>
public static class LanguageChoice
{
    private static string PathIn(string folder) => Path.Combine(folder, "language");

    /// <summary>Makes the texts use the saved choice.</summary>
    public static void Load(string folder)
    {
        string? saved = null;
        try
        {
            if (File.Exists(PathIn(folder))) saved = File.ReadAllText(PathIn(folder)).Trim();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The system's language is a good replacement.
        }
        Text.Language = Text.Languages.Contains(saved) ? saved : null;
    }

    /// <param name="language">One of <see cref="Text.Languages"/>, or null for the system's.</param>
    public static void Save(string folder, string? language)
    {
        Text.Language = language;
        if (language is null) File.Delete(PathIn(folder));
        else File.WriteAllText(PathIn(folder), language + "\n");
    }
}
