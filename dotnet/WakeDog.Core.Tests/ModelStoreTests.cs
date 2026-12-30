using WakeDog.Core;

namespace WakeDog.Tests;

public sealed class ModelStoreTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly ModelStore _store;

    public ModelStoreTests() => _store = new ModelStore(_folder.File("data"), TestFiles.Catalog);

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void ImportsListsAndDeletesAWord()
    {
        TestFiles.RequireModels();
        var source = _folder.File("Hey_Jarvis.onnx");
        File.Copy(TestFiles.WordModel("hey_jarvis"), source);
        File.SetAttributes(source, FileAttributes.ReadOnly);

        var word = _store.Import(source);
        File.SetAttributes(source, FileAttributes.Normal);
        Assert.Equal("hey_jarvis_2", word.Id); // The catalog's id stays free for the download.
        Assert.Equal("Hey Jarvis", word.DisplayName);
        Assert.Equal(TestFiles.Word("hey_jarvis").File.Sha256, word.File.Sha256);
        Assert.Equal([word], _store.Words());
        WakeWordEngine.ValidateWordModel(_store.WordModel(word.Id));

        _store.Delete(word.Id);
        Assert.Empty(_store.Words());
    }

    [Fact]
    public void AFailedImportLeavesNothingBehind()
    {
        var source = _folder.File("notes.onnx");
        File.WriteAllText(source, "hello");
        Assert.Throws<InvalidModelException>(() => _store.Import(source));
        Assert.Empty(Directory.GetFiles(_folder.File("data"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void RemovesTheSharedModelsThatOldVersionsDownloaded()
    {
        var old = Directory.CreateDirectory(_folder.File("old/models/common"));
        File.WriteAllText(Path.Combine(old.FullName, "melspectrogram.onnx"), "old");
        _ = new ModelStore(_folder.File("old"), TestFiles.Catalog, cleanUp: false);
        Assert.True(Directory.Exists(old.FullName));
        _ = new ModelStore(_folder.File("old"), TestFiles.Catalog);
        Assert.False(Directory.Exists(old.FullName));
    }

    [Fact]
    public async Task ADamagedDownloadIsNotInstalled()
    {
        TestFiles.RequireModels(); // Means that this computer may use the network for tests.
        var word = TestFiles.Word("hey_rhasspy");
        word = word with { File = word.File with { Sha256 = new string('0', 64) } };
        var store = new ModelStore(_folder.File("other"), TestFiles.Catalog);
        await Assert.ThrowsAsync<ModelStoreException>(() =>
            store.DownloadAsync(word, cancel: TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(_folder.File("other"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task DownloadsAWord()
    {
        TestFiles.RequireModels();
        await _store.DownloadAsync(TestFiles.Word("hey_rhasspy"), cancel: TestContext.Current.CancellationToken);
        Assert.Equal([TestFiles.Word("hey_rhasspy")], _store.Words());
    }

    [Fact]
    public async Task ADownloadThatIsNotAWakeWordIsNotInstalled()
    {
        TestFiles.RequireModels();
        // A real download with the right SHA-256, but it is another kind of model.
        var file = new ModelFile
        {
            Name = "embedding_model.onnx",
            Url = "https://github.com/dscripka/openWakeWord/releases/download/v0.5.1/embedding_model.onnx",
            Sha256 = "70d164290c1d095d1d4ee149bc5e00543250a7316b59f31d056cff7bd3075c1f",
            SizeBytes = 1326578,
        };
        var word = TestFiles.Word("hey_rhasspy") with { Id = "not_a_word", File = file };
        await Assert.ThrowsAsync<InvalidModelException>(() =>
            _store.DownloadAsync(word, cancel: TestContext.Current.CancellationToken));
        Assert.Empty(_store.Words());
        Assert.False(File.Exists(_store.WordModel("not_a_word")));
    }

    [Fact]
    public async Task DownloadsASharedWord()
    {
        TestFiles.RequireModels();
        var words = await _store.SharedWordsAsync(TestContext.Current.CancellationToken);
        Assert.NotEmpty(words);
        Assert.DoesNotContain(words, word => word.Id == "hey_jarvis");
        await _store.DownloadAsync(words[0], cancel: TestContext.Current.CancellationToken);
        Assert.Equal([words[0]], _store.Words());
    }

    [Fact]
    public void SettingsSurviveSaving()
    {
        Assert.Equal(WakeSettings.Default, _store.LoadSettings());
        _store.Save(WakeSettings.Default.With(new WordSetting { ModelId = "a", Enabled = false, Threshold = 0.35 }));
        var word = Assert.Single(_store.LoadSettings().Words);
        Assert.Equal(new WordSetting { ModelId = "a", Enabled = false, Threshold = 0.35 }, word);
    }
}
