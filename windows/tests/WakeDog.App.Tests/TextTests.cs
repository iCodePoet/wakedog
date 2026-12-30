using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace WakeDog.Tests;

public sealed class TextTests
{
    private static readonly string Source = Path.Combine(TestFiles.Repository, "windows", "src", "WakeDog");

    /// <summary>Key to the placeholders of its text, such as "{0:0.00}".</summary>
    private static Dictionary<string, string> Placeholders(string file) => XDocument.Load(Path.Combine(Source, file)).Root!
        .Elements("data").ToDictionary(
            data => data.Attribute("name")!.Value,
            data => string.Join(' ', Regex.Matches(data.Element("value")!.Value, @"\{.+?\}").Select(match => match.Value).Order()));

    [Fact]
    public void BothLanguagesHaveEveryTextThatTheAppUses()
    {
        var english = Placeholders("Strings.resx");
        Assert.Equal(english, Placeholders("Strings.ko.resx"));

        var code = string.Join('\n', Directory.GetFiles(Source).Where(file => file.EndsWith(".cs") || file.EndsWith(".xaml")).Select(File.ReadAllText));
        var used = Regex.Matches(code, """(?:local:Tr |Text\.Get\(")([a-z_]+)""").Select(match => match.Groups[1].Value);
        Assert.All(used, key => Assert.Contains(key, english.Keys));
        Assert.All(english.Keys, key => Assert.Matches($@"local:Tr {key}\}}|""{key}""", code));
    }
}
