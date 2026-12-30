using System.Security.Cryptography;

namespace WakeDog.Core;

/// <summary>A download or import failed for a reason that the message explains.</summary>
public sealed class ModelStoreException(string message) : Exception(message);

/// <summary>The models and settings on this computer. Calls that change something must not overlap.</summary>
public sealed class ModelStore
{
    /// <summary>The words that people shared. See spec/README.md.</summary>
    private const string SharedList = "https://raw.githubusercontent.com/iCodePoet/wakedog-models/main/index.json";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };
    private static readonly HttpClient ListHttp = new() { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 5 * 1024 * 1024 };

    private readonly string _commonFolder;
    private readonly string _wordsFolder;
    private readonly string _settingsFile;

    public Catalog Catalog { get; }

    /// <param name="cleanUp">
    /// Deletes what was left behind when the app was closed during a download or an import. Not for a folder
    /// that another WakeDog may be downloading to.
    /// </param>
    public ModelStore(string folder, Catalog catalog, bool cleanUp = true)
    {
        Catalog = catalog;
        _commonFolder = Path.Combine(folder, "models", "common");
        _wordsFolder = Path.Combine(folder, "models", "words");
        _settingsFile = Path.Combine(folder, "settings.json");
        Directory.CreateDirectory(_commonFolder);
        Directory.CreateDirectory(_wordsFolder);
        if (!cleanUp) return;
        foreach (var file in new[] { _commonFolder, _wordsFolder }.SelectMany(path => Directory.GetFiles(path, "*.tmp")))
        {
            TryDelete(file);
        }
    }

    /// <summary>Whether the two models that every word needs are here.</summary>
    public bool IsCommonReady => !MissingCommonFiles.Any();

    private IEnumerable<ModelFile> MissingCommonFiles =>
        Catalog.Common.Files.Select(entry => entry.File).Where(file => !File.Exists(CommonPath(file)));

    private string CommonPath(ModelFile file) => Path.Combine(_commonFolder, file.Name);

    public string CommonModel(CommonRole role) => CommonPath(
        Catalog.Common.Files.FirstOrDefault(entry => entry.Role == role)?.File
        ?? throw new ModelStoreException($"The catalog has no {role} model"));

    public string WordModel(string id) => Path.Combine(_wordsFolder, $"{id}.onnx");

    private string ManifestFile(string id) => Path.Combine(_wordsFolder, $"{id}.json");

    /// <summary>The installed words. Files that cannot be read are skipped.</summary>
    public IReadOnlyList<ModelManifest> Words()
    {
        List<ModelManifest> words = [];
        foreach (var file in Directory.EnumerateFiles(_wordsFolder, "*.json"))
        {
            try
            {
                var word = Spec.ParseManifest(File.ReadAllText(file));
                if (File.Exists(WordModel(word.Id))) words.Add(word);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or UnsupportedFileException)
            {
            }
        }
        return [.. words.OrderBy(word => word.DisplayName, StringComparer.CurrentCulture)];
    }

    /// <summary>Gets the list of words that people shared, without those that the catalog already has.</summary>
    public async Task<IReadOnlyList<ModelManifest>> SharedWordsAsync(CancellationToken cancel = default)
    {
        var words = Spec.ParseSharedList(await ListHttp.GetStringAsync(SharedList, cancel).ConfigureAwait(false));
        return [.. words.ExceptBy(Catalog.Words.Select(word => word.Id), word => word.Id)];
    }

    /// <summary>Downloads the word, and the common models when they are missing. The progress goes from 0 to 1.</summary>
    /// <exception cref="InvalidModelException">What was downloaded is not a wake word model.</exception>
    public async Task DownloadAsync(ModelManifest word, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        List<(ModelFile File, string Target)> jobs = [.. MissingCommonFiles.Select(file => (file, CommonPath(file)))];
        jobs.Add((word.File, WordModel(word.Id)));
        var total = Math.Max(1, jobs.Sum(job => job.File.SizeBytes));
        long done = 0;
        foreach (var (file, target) in jobs)
        {
            await FetchAsync(file, target, isWord: file == word.File, bytes => progress?.Report(Math.Min(1, (double)(done + bytes) / total)), cancel)
                .ConfigureAwait(false);
            done += file.SizeBytes;
        }
        Save(word);
    }

    private static async Task FetchAsync(ModelFile file, string target, bool isWord, Action<long> onBytes, CancellationToken cancel)
    {
        if (!Uri.TryCreate(file.Url, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
            throw new ModelStoreException($"{file.Name} has no download address");

        var temporary = $"{target}.tmp";
        try
        {
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new ModelStoreException($"{file.Name}: HTTP {(int)response.StatusCode}");
            await using (var from = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false))
            await using (var to = File.Create(temporary))
            {
                var buffer = new byte[81920];
                long bytes = 0;
                int count;
                while ((count = await from.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
                {
                    bytes += count;
                    if (bytes > file.SizeBytes) break;
                    await to.WriteAsync(buffer.AsMemory(0, count), cancel).ConfigureAwait(false);
                    onBytes(bytes);
                }
            }
            if (Sha256(temporary) != file.Sha256) throw new ModelStoreException($"{file.Name}: the downloaded file is damaged");
            // Anyone can share a word, so it gets the same check as an imported file.
            if (isWord) WakeWordEngine.ValidateWordModel(temporary);
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    /// <summary>Copies the .onnx file into the app after checking that it is a wake word model.</summary>
    /// <exception cref="InvalidModelException">It is not a wake word model.</exception>
    public ModelManifest Import(string path)
    {
        // Check the copy rather than the original, which could change in between.
        var copy = Path.Combine(_wordsFolder, $"import-{Guid.NewGuid():N}.tmp");
        try
        {
            if (new FileInfo(path).Length > Spec.MaxModelBytes) throw new ModelStoreException("The file is larger than expected");
            File.Copy(path, copy);
            // The original can be read-only, and then so is the copy.
            File.SetAttributes(copy, FileAttributes.Normal);
            WakeWordEngine.ValidateWordModel(copy);

            var fileName = Path.GetFileName(path);
            var taken = Words().Concat(Catalog.Words).Select(word => word.Id).ToHashSet();
            var word = new ModelManifest
            {
                SchemaVersion = Spec.SchemaVersion,
                Id = Spec.IdFromFileName(fileName, taken),
                DisplayName = Spec.NameWithoutExtension(fileName).Replace('_', ' '),
                Pipeline = Spec.Pipeline,
                File = new ModelFile { Name = fileName, Sha256 = Sha256(copy), SizeBytes = new FileInfo(copy).Length },
            };
            File.Move(copy, WordModel(word.Id), overwrite: true);
            Save(word);
            return word;
        }
        finally
        {
            TryDelete(copy);
        }
    }

    public void Delete(string id)
    {
        File.Delete(ManifestFile(id));
        File.Delete(WordModel(id));
    }

    /// <summary>The settings file from spec/README.md, or the defaults when there is none that can be read.</summary>
    public WakeSettings LoadSettings()
    {
        try
        {
            return Spec.ParseSettings(File.ReadAllText(_settingsFile));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or UnsupportedFileException)
        {
            return WakeSettings.Default;
        }
    }

    public void Save(WakeSettings settings) => Write(_settingsFile, Spec.Serialize(settings));

    private void Save(ModelManifest word) => Write(ManifestFile(word.Id), Spec.Serialize(word));

    /// <summary>Writes another file first, so that a crash cannot leave half a file.</summary>
    private static void Write(string path, string text)
    {
        var temporary = $"{path}.tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }

    private static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
