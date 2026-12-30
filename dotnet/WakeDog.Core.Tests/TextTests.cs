using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace WakeDog.Tests;

public sealed class TextTests
{
    private static readonly string Source = Path.Combine(TestFiles.Repository, "dotnet", "WakeDog.Presentation");

    /// <summary>Everything that uses the texts. The Windows and Linux apps share them.</summary>
    private static readonly string[] Users =
        [Source, .. new[] { "windows", "linux" }.Select(app => Path.Combine(TestFiles.Repository, app, "src", "WakeDog"))];

    /// <summary>Key to the placeholders of its text, such as "{0:0.00}".</summary>
    private static Dictionary<string, string> Placeholders(string file) => XDocument.Load(Path.Combine(Source, file)).Root!
        .Elements("data").ToDictionary(
            data => data.Attribute("name")!.Value,
            data => string.Join(' ', Regex.Matches(data.Element("value")!.Value, @"\{.+?\}").Select(match => match.Value).Order()));

    [Fact]
    public void EveryLanguageHasEveryTextThatTheAppsUse()
    {
        var english = Placeholders("Strings.resx");
        Assert.All(Directory.GetFiles(Source, "Strings.*.resx"), file => Assert.Equal(english, Placeholders(file)));

        var code = string.Join('\n', Users.SelectMany(Directory.GetFiles)
            .Where(file => file.EndsWith(".cs") || file.EndsWith(".xaml") || file.EndsWith(".axaml")).Select(File.ReadAllText));
        var used = Regex.Matches(code, """(?:local:Tr |Text\.Get\(")([a-z_]+)""").Select(match => match.Groups[1].Value);
        Assert.All(used, key => Assert.Contains(key, english.Keys));
        Assert.All(english.Keys, key => Assert.Matches($@"local:Tr {key}\}}|""{key}""", code));
    }

    [Fact]
    public void ListsEveryTranslation()
    {
        var files = Directory.GetFiles(Source, "Strings.*.resx").Select(file => Path.GetFileName(file).Split('.')[1]);
        Assert.Equal(files.Order(StringComparer.Ordinal).Prepend("en"), Text.Languages);
        Assert.Equal("English", Text.LanguageName("en"));
        Assert.Equal("한국어", Text.LanguageName("ko"));
    }

    [Fact]
    public void RemembersTheChosenLanguage()
    {
        using var folder = new TemporaryFolder();
        try
        {
            LanguageChoice.Save(folder.Path, "ko");
            Assert.Equal("듣기 시작", Text.Get("start"));
            Assert.Equal("점수 0.50", Text.Get("score", 0.5));
            LanguageChoice.Save(folder.Path, "en");
            Assert.Equal("Start listening", Text.Get("start"));

            Text.Language = null;
            LanguageChoice.Load(folder.Path);
            Assert.Equal("en", Text.Language);

            LanguageChoice.Save(folder.Path, null);
            LanguageChoice.Load(folder.Path);
            Assert.Null(Text.Language);

            // Such as a file from a version that had another translation.
            File.WriteAllText(Path.Combine(folder.Path, "language"), "tlh");
            LanguageChoice.Load(folder.Path);
            Assert.Null(Text.Language);
        }
        finally
        {
            Text.Language = null;
        }
    }
}
