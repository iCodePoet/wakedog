using System.Text;
using WakeDog.Core;

namespace WakeDog.Tests;

/// <summary>
/// Runs the window and the icon in the notification area with the real models. A recording takes the
/// place of the microphone, so this does not say how well a real voice is recognized.
/// </summary>
public sealed class AppTests : IDisposable
{
    private readonly UiThread _ui;
    private readonly TemporaryFolder _folder = new();
    private AppModel? _model;
    private MainWindow? _window;

    public AppTests(UiThread ui)
    {
        TestFiles.RequireModels();
        _ui = ui;
        _ui.UseLanguage("en-US");
    }

    public void Dispose()
    {
        _ui.Run(() =>
        {
            _window?.StaysOpen = false;
            _window?.Close();
            _model?.Dispose();
            Text.Language = null;
        });
        _folder.Dispose();
    }

    private (AppModel, MainWindow) Open(RecordingSource source, params string[] installed)
    {
        if (installed.Length > 0) TestFiles.Store(_folder.Path, installed).Save(WakeSettings.Default with
        {
            Words = [.. installed.Select(id => new WordSetting { ModelId = id })],
        });
        return _ui.Run(() =>
        {
            _model = new AppModel(_folder.Path, source, _ui.Post);
            _window = new MainWindow(_model);
            _window.Show();
            return (_model, _window);
        });
    }

    [Fact]
    public void DetectsAWordAlsoWithTheWindowClosed()
    {
        var (model, window) = Open(new RecordingSource("hey_jarvis_synth.wav"), "hey_jarvis");
        var tray = _ui.Run(() => new TrayIcon(model, open: () => { }, quit: () => { }));
        _ui.Screenshot(window, "ready");

        _ui.Run(model.Start);
        _ui.WaitUntil("a word was heard", () => model.Detections.Count > 0);
        _ui.Screenshot(window, "detected");
        Assert.Equal("Heard “hey jarvis”", _ui.Run(() => model.Title));

        var hidden = 0;
        _ui.Run(() =>
        {
            window.HiddenWhileListening += () => hidden++;
            window.Close();
        });
        Assert.False(_ui.Run(() => window.IsVisible));
        Assert.Equal(1, hidden);
        var before = _ui.Run(() => model.Detections.Count);
        _ui.WaitUntil("it was heard again", () => model.Detections.Count > before);

        _ui.Run(window.Show);
        _ui.Run(model.Stop);
        Assert.True(_ui.Run(() => model.IsStopped));
        _ui.Run(tray.Dispose);
    }

    [Fact]
    public void DoesNotDetectAnotherSentence()
    {
        var (model, _) = Open(new RecordingSource("weather_synth.wav", speed: 4), "hey_jarvis");
        _ui.Run(model.Start);
        _ui.WaitUntil("it hears something", () => model.Level > 0);
        // The recording takes about 5 seconds, so this plays all of it at least twice.
        Thread.Sleep(3000);
        Assert.True(_ui.Run(() => model.IsListening && model.Words[0].Score is not null));
        Assert.Empty(_ui.Run(() => model.Detections.ToArray()));
    }

    [Fact]
    public void ChangesWhileListening()
    {
        var source = new RecordingSource("weather_synth.wav");
        var (model, _) = Open(source, "hey_jarvis", "alexa");
        _ui.Run(model.Start);
        _ui.WaitUntil("both words have a score", () => model.Words.All(word => word.Score is not null));

        _ui.Run(() => model.Words[0].Sensitivity = 0.7);
        Assert.Equal(1, source.Opened);
        Assert.Equal(0.3, _ui.Run(() => model.Words[0].Threshold));

        _ui.Run(() => model.Words[0].Enabled = false);
        _ui.WaitUntil("it listens for the other word", () => source.Opened == 2 && model.Words[1].Score is not null);
        Assert.Null(_ui.Run(() => model.Words[0].Score));

        _ui.Run(() => model.Delete(model.Words[1]));
        Assert.True(_ui.Run(() => model.IsStopped && !model.CanStart));
        _ui.Run(model.Dispose);
        Assert.Equal([new WordSetting { ModelId = "alexa", Enabled = false, Threshold = 0.3 }],
            new ModelStore(_folder.Path, TestFiles.Catalog).LoadSettings().Words);
    }

    [Fact]
    public async Task ShowsAndDownloadsSharedWords()
    {
        var (model, window) = Open(new RecordingSource("weather_synth.wav"));
        Assert.DoesNotContain(true, _ui.Run(() => model.Available.Select(item => item.IsShared).ToArray()));
        await _ui.RunAsync(model.LoadSharedAsync);
        Assert.Null(_ui.Run(() => model.Message));
        Assert.False(_ui.Run(() => model.CanLoadShared || model.IsLoadingShared));
        var item = _ui.Run(() => model.Available.First(item => item.IsShared));
        Assert.StartsWith("Shared by", item.QualityText);
        _ui.Screenshot(window, "shared");

        await _ui.RunAsync(() => model.DownloadAsync(item));
        Assert.Null(_ui.Run(() => model.Message));
        Assert.True(_ui.Run(() => model.CanStart));
        Assert.DoesNotContain(item.Word.Id, _ui.Run(() => model.Available.Select(other => other.Word.Id).ToArray()));
    }

    [Fact]
    public async Task DownloadsAndImports()
    {
        var (model, window) = Open(new RecordingSource("weather_synth.wav"));
        Assert.False(_ui.Run(() => model.CanStart || model.CanImport));
        _ui.Screenshot(window, "new");

        await _ui.RunAsync(() => model.DownloadAsync(model.Available.Single(item => item.Word.Id == "hey_rhasspy")));
        Assert.Null(_ui.Run(() => model.Message));
        Assert.True(_ui.Run(() => model.CanStart && model.CanImport));
        Assert.DoesNotContain("hey_rhasspy", _ui.Run(() => model.Available.Select(item => item.Word.Id).ToArray()));

        var file = _folder.File("My Word.onnx");
        File.Copy(TestFiles.WordModel("hey_jarvis"), file);
        await _ui.RunAsync(() => model.ImportAsync(file));
        Assert.Equal("Added “My Word”", _ui.Run(() => model.Message));
        Assert.True(_ui.Run(() => model.Words.Single(item => item.Word.Id == "my_word").Enabled));

        File.WriteAllText(file, "hello");
        await _ui.RunAsync(() => model.ImportAsync(file));
        Assert.StartsWith("Import failed: this is not", _ui.Run(() => model.Message));
        Assert.Equal(2, _ui.Run(() => model.Words.Count));
        _ui.Screenshot(window, "imported");
    }

    [Fact]
    public void ExplainsABlockedMicrophone()
    {
        var (model, window) = Open(new RecordingSource("weather_synth.wav") { Denied = true }, "hey_jarvis");
        _ui.Run(model.Start);
        _ui.WaitUntil("it says so", () => model.MicrophoneDenied);
        _ui.Screenshot(window, "blocked");
        _ui.Run(model.Stop);
        Assert.False(_ui.Run(() => model.MicrophoneDenied));
    }

    [Theory]
    [InlineData("en-US", "license")]
    [InlineData("ko-KR", "license-ko")]
    public void ShowsTheLicense(string language, string screenshot)
    {
        _ui.UseLanguage(language);
        var license = _ui.Run(() =>
        {
            var window = new LicenseWindow(TestFiles.Word("hey_jarvis"), TestFiles.Catalog.Common, includesCommon: true);
            window.Show();
            return window;
        });
        _ui.Screenshot(license, screenshot);
        _ui.Run(license.Close);
    }

    [Fact]
    public void SpeaksKorean()
    {
        _ui.UseLanguage("ko-KR");
        var (model, window) = Open(new RecordingSource("hey_jarvis_synth.wav"), "hey_jarvis");
        _ui.Run(model.Start);
        _ui.WaitUntil("a word was heard", () => model.Detections.Count > 0);
        Assert.Equal("“hey jarvis” 감지", _ui.Run(() => model.Title));
        _ui.Screenshot(window, "detected-ko");
    }

    [Fact]
    public void ChangesTheLanguageWhileListening()
    {
        var (model, window) = Open(new RecordingSource("hey_jarvis_synth.wav"), "hey_jarvis");
        var tray = _ui.Run(() => new TrayIcon(model, open: () => { }, quit: () => { }));
        _ui.Run(model.Start);
        _ui.WaitUntil("a word was heard", () => model.Detections.Count > 0);
        _ui.Run(() =>
        {
            Assert.Equal(["System language", "English", "한국어"], model.Languages.Select(item => item.Name));
            Assert.Same(model.Languages[0], window.LanguageBox.SelectedItem);
            window.LanguageBox.SelectedItem = model.Languages.Single(item => item.Code == "ko");
        });
        _ui.WaitUntil("the window is in Korean", () => (string)window.StopButton.Content == "중지");
        Assert.True(_ui.Run(() => model.IsListening));
        _ui.Run(window.LanguageBox.BringIntoView);
        _ui.Screenshot(window, "language-ko");
        _ui.Run(tray.Dispose);

        // The next start uses it too, whatever the system's language is.
        _ui.Run(() =>
        {
            Text.Language = null;
            LanguageChoice.Load(_folder.Path);
            Assert.Equal("듣기 시작", Text.Get("start"));
            model.Language = model.Languages[0];
        });
        _ui.WaitUntil("the window is in the system's language", () => (string)window.StopButton.Content == "Stop");
        Assert.Same(model.Languages[0], _ui.Run(() => window.LanguageBox.SelectedItem));
    }

    /// <summary>See "ONNX Runtime" in windows/README.md.</summary>
    [Fact]
    public void OnnxRuntimeCannotSendUsageData()
    {
        var library = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "onnxruntime.dll"));
        // Marks events for Windows' own usage data collection.
        var microsoftTelemetryGroup = new Guid("4f50731a-89cf-4782-b3e0-dce8c90476ba").ToByteArray();
        Assert.Equal(-1, library.AsSpan().IndexOf(microsoftTelemetryGroup));
        // The uploader that newer versions have built in.
        Assert.Equal(-1, library.AsSpan().IndexOf(Encoding.ASCII.GetBytes("events.data.microsoft.com")));
    }
}
