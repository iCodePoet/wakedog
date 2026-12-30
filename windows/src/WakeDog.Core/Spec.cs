using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace WakeDog.Core;

/// <summary>A file that does not follow spec/README.md, or a version of it that this app does not know.</summary>
public sealed class UnsupportedFileException(string message) : Exception(message);

/// <summary>C# side of the files described in spec/README.md.</summary>
public static partial class Spec
{
    public const int SchemaVersion = 1;
    public const string Pipeline = "openwakeword-v1";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
        WriteIndented = true,
        // The files are never put into a web page, so words such as "헤이" can stay readable.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static Catalog ParseCatalog(string json)
    {
        var catalog = Parse<Catalog>(json);
        RequireVersion(catalog.SchemaVersion);
        RequirePipeline(catalog.Common.Pipeline);
        foreach (var word in catalog.Words) Check(word);
        return catalog;
    }

    public static ModelManifest ParseManifest(string json)
    {
        var manifest = Parse<ModelManifest>(json);
        Check(manifest);
        return manifest;
    }

    public static WakeSettings ParseSettings(string json)
    {
        var settings = Parse<WakeSettings>(json);
        RequireVersion(settings.SchemaVersion);
        return settings;
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json);

    private static T Parse<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Json) ?? throw new UnsupportedFileException("The file is empty");
        }
        catch (JsonException error)
        {
            throw new UnsupportedFileException(error.Message);
        }
    }

    private static void Check(ModelManifest manifest)
    {
        RequireVersion(manifest.SchemaVersion);
        RequirePipeline(manifest.Pipeline);
        if (!IsValidId(manifest.Id)) throw new UnsupportedFileException($"Invalid model id: {manifest.Id}");
    }

    private static void RequireVersion(int version)
    {
        if (version != SchemaVersion) throw new UnsupportedFileException($"Unsupported schemaVersion: {version}");
    }

    private static void RequirePipeline(string name)
    {
        if (name != Pipeline) throw new UnsupportedFileException($"Unsupported pipeline: {name}");
    }

    /// <summary>Ids become file names, so they are limited to characters that are safe on every platform.</summary>
    public static bool IsValidId(string id) => ValidId().IsMatch(id);

    /// <summary>Turns a file name such as "Hey-Claude v2.onnx" into an id that is not in <paramref name="taken"/>.</summary>
    public static string IdFromFileName(string fileName, IReadOnlySet<string> taken)
    {
        var name = NotAllowedInId().Replace(NameWithoutExtension(fileName).ToLowerInvariant(), "_").Trim('_');
        // "con", "nul" and a few others are device names on Windows and cannot be file names.
        if (name.Length == 0 || ReservedName().IsMatch(name)) name = $"model_{name}".TrimEnd('_');
        var id = name[..Math.Min(name.Length, 48)];
        if (!taken.Contains(id)) return id;
        for (var number = 2; ; number++)
        {
            if (!taken.Contains($"{id}_{number}")) return $"{id}_{number}";
        }
    }

    internal static string NameWithoutExtension(string fileName) =>
        fileName.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase) ? fileName[..^5] : fileName;

    [GeneratedRegex(@"\A[a-z0-9_]{1,64}\z")]
    private static partial Regex ValidId();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotAllowedInId();

    [GeneratedRegex(@"\A(con|prn|aux|nul|com[0-9]|lpt[0-9])\z")]
    private static partial Regex ReservedName();
}

public sealed record License
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Url { get; init; }
    public bool NonCommercial { get; init; }
}

public sealed record ModelFile
{
    public required string Name { get; init; }
    public required string Sha256 { get; init; }
    public required long SizeBytes { get; init; }
    public string? Url { get; init; }
}

public sealed record ModelManifest
{
    public required int SchemaVersion { get; init; }
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public string? Language { get; init; }
    public required string Pipeline { get; init; }
    public required ModelFile File { get; init; }
    public double RecommendedThreshold { get; init; } = 0.5;
    public License? License { get; init; }
    public string? Attribution { get; init; }
    public string? Source { get; init; }
}

public enum CommonRole
{
    Melspectrogram,
    Embedding,
}

public sealed record CommonFile
{
    public required CommonRole Role { get; init; }
    public required ModelFile File { get; init; }
}

public sealed record CommonModels
{
    public required string Pipeline { get; init; }
    public required IReadOnlyList<CommonFile> Files { get; init; }
    public required License License { get; init; }
    public required string Attribution { get; init; }
    public required string Source { get; init; }
}

public sealed record Catalog
{
    public required int SchemaVersion { get; init; }
    public required CommonModels Common { get; init; }
    public required IReadOnlyList<ModelManifest> Words { get; init; }
}

public sealed record WordSetting
{
    public required string ModelId { get; init; }
    public bool Enabled { get; init; } = true;

    /// <summary>A lower value is more sensitive.</summary>
    public double Threshold { get; init; } = 0.5;
}

public sealed record WakeSettings
{
    public required int SchemaVersion { get; init; }
    public IReadOnlyList<WordSetting> Words { get; init; } = [];
    public int TriggerFrames { get; init; } = 1;
    public int CooldownMs { get; init; } = 2000;

    public static WakeSettings Default { get; } = new() { SchemaVersion = Spec.SchemaVersion };

    public WordSetting? Word(string id) => Words.FirstOrDefault(word => word.ModelId == id);

    public WakeSettings With(WordSetting word) => this with
    {
        Words = Word(word.ModelId) is { } old
            ? [.. Words.Select(other => ReferenceEquals(other, old) ? word : other)]
            : [.. Words, word],
    };

    public WakeSettings Without(string id) => this with { Words = [.. Words.Where(word => word.ModelId != id)] };
}
