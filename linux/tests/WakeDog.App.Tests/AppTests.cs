using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WakeDog.Core;
using WakeDog.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace WakeDog.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().UseHarfBuzz().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>
/// Runs the window with the real models but without a display. A recording takes the place of the microphone,
/// so this does not say how well a real voice is recognized.
/// </summary>
public sealed class AppTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private AppModel? _model;
    private MainWindow? _window;

    public AppTests() => TestFiles.RequireModels();

    public void Dispose()
    {
        _model?.Dispose();
        _folder.Dispose();
        Text.Language = null;
    }

    private (AppModel, MainWindow) Open(RecordingSource source, params string[] installed)
    {
        UseLanguage("en");
        if (installed.Length > 0) TestFiles.Store(_folder.Path, installed).Save(WakeSettings.Default with
        {
            Words = [.. installed.Select(id => new WordSetting { ModelId = id })],
        });
        _model = new AppModel(_folder.Path, source, action => Dispatcher.UIThread.Post(action));
        _window = new MainWindow(_model);
        _window.Show();
        return (_model, _window);
    }

    private static void UseLanguage(string name) => CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);

    private static async Task WaitUntil(string what, Func<bool> condition)
    {
        var end = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < end, $"Timed out waiting until {what}");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Saves what the window shows in linux/screenshots/.</summary>
    private static void Screenshot(Window window, string name)
    {
        window.SetRenderScaling(2);
        Dispatcher.UIThread.RunJobs();
        var folder = Directory.CreateDirectory(Path.Combine(TestFiles.Repository, "linux", "screenshots"));
        using var picture = window.CaptureRenderedFrame();
        Assert.NotNull(picture);
        picture.Save(Path.Combine(folder.FullName, $"{name}.png"), new PngBitmapEncoderOptions());
    }

    [AvaloniaFact]
    public async Task DetectsAWordAlsoWithTheWindowClosed()
    {
        var (model, window) = Open(new RecordingSource("hey_jarvis_synth.wav"), "hey_jarvis");
        window.HasTray = true;
        Screenshot(window, "ready");

        model.Start();
        await WaitUntil("a word was heard", () => model.Detections.Count > 0);
        Screenshot(window, "detected");
        Assert.Equal("Heard “hey jarvis”", model.Title);

        var hidden = 0;
        window.HiddenWhileListening += () => hidden++;
        window.Close();
        Assert.False(window.IsVisible);
        Assert.Equal(1, hidden);
        var before = model.Detections.Count;
        await WaitUntil("it was heard again", () => model.Detections.Count > before);

        window.Open();
        Assert.True(window.IsVisible);
        model.Stop();
        Assert.True(model.IsStopped);
    }

    [AvaloniaFact]
    public void QuitsWithTheWindowWhenThereIsNoIconToOpenItAgain()
    {
        var (_, window) = Open(new RecordingSource("weather_synth.wav"), "hey_jarvis");
        var quit = 0;
        window.Quit += () => quit++;
        window.Close();
        Assert.Equal(1, quit);
    }

    [AvaloniaFact]
    public async Task DoesNotDetectAnotherSentence()
    {
        var (model, _) = Open(new RecordingSource("weather_synth.wav", speed: 4), "hey_jarvis");
        model.Start();
        await WaitUntil("it hears something", () => model.Level > 0);
        // The recording takes about 5 seconds, so this plays all of it at least twice.
        await Task.Delay(3000, TestContext.Current.CancellationToken);
        Assert.True(model.IsListening && model.Words[0].Score is not null);
        Assert.Empty(model.Detections);
    }

    [AvaloniaFact]
    public async Task ChangesWhileListening()
    {
        var source = new RecordingSource("weather_synth.wav");
        var (model, _) = Open(source, "hey_jarvis", "alexa");
        model.Start();
        await WaitUntil("both words have a score", () => model.Words.All(word => word.Score is not null));

        model.Words[0].Sensitivity = 0.7;
        Assert.Equal(1, source.Opened);
        Assert.Equal(0.3, model.Words[0].Threshold);
        await WaitUntil("it is saved", () => Saved().Contains(new WordSetting { ModelId = "alexa", Threshold = 0.3 }));

        model.Words[0].Enabled = false;
        await WaitUntil("it listens for the other word", () => source.Opened == 2 && model.Words[1].Score is not null);
        Assert.Null(model.Words[0].Score);

        model.Delete(model.Words[1]);
        Assert.True(model.IsStopped && !model.CanStart);
        model.Dispose();
        Assert.Equal([new WordSetting { ModelId = "alexa", Enabled = false, Threshold = 0.3 }], Saved());

        IReadOnlyList<WordSetting> Saved() => new ModelStore(_folder.Path, TestFiles.Catalog).LoadSettings().Words;
    }

    [AvaloniaFact]
    public async Task DownloadsAndImports()
    {
        var (model, window) = Open(new RecordingSource("weather_synth.wav"));
        Assert.False(model.CanStart || model.CanImport);
        Screenshot(window, "new");

        await model.DownloadAsync(model.Available.Single(item => item.Word.Id == "hey_rhasspy"));
        Assert.Null(model.Message);
        Assert.True(model.CanStart && model.CanImport);

        var file = _folder.File("My Word.onnx");
        File.Copy(TestFiles.WordModel("hey_jarvis"), file);
        await model.ImportAsync(file);
        Assert.Equal("Added “My Word”", model.Message);
        Assert.True(model.Words.Single(item => item.Word.Id == "my_word").Enabled);

        File.WriteAllText(file, "hello");
        await model.ImportAsync(file);
        Assert.StartsWith("Import failed: this is not", model.Message);
        Screenshot(window, "imported");
    }

    [AvaloniaFact]
    public async Task ShowsAndDownloadsSharedWords()
    {
        var (model, window) = Open(new RecordingSource("weather_synth.wav"));
        Assert.DoesNotContain(model.Available, item => item.IsShared);
        await model.LoadSharedAsync();
        Assert.Null(model.Message);
        Assert.False(model.CanLoadShared || model.IsLoadingShared);
        var item = model.Available.First(item => item.IsShared);
        Assert.StartsWith("Shared by", item.QualityText);
        Screenshot(window, "shared");
        var license = new LicenseWindow(item.Word, model.Catalog.Common, includesCommon: true);
        license.Show();
        Screenshot(license, "license-shared");
        license.Close();

        await model.DownloadAsync(item);
        Assert.Null(model.Message);
        Assert.True(model.CanStart);
        Assert.DoesNotContain(model.Available, other => other.Word.Id == item.Word.Id);
        Assert.Equal(item.Word.RecommendedThreshold, model.Words.Single().Threshold);
    }

    [AvaloniaFact]
    public async Task ExplainsABlockedMicrophone()
    {
        var (model, window) = Open(new RecordingSource("weather_synth.wav") { Denied = true }, "hey_jarvis");
        model.Start();
        await WaitUntil("it says so", () => model.MicrophoneDenied);
        Screenshot(window, "blocked");
        model.Stop();
        Assert.False(model.MicrophoneDenied);
    }

    [AvaloniaTheory]
    [InlineData("en", "license")]
    [InlineData("ko", "license-ko")]
    public void ShowsTheLicense(string language, string screenshot)
    {
        UseLanguage(language);
        var window = new LicenseWindow(TestFiles.Word("hey_jarvis"), TestFiles.Catalog.Common, includesCommon: true);
        window.Show();
        Screenshot(window, screenshot);
        window.Close();
    }

    [AvaloniaFact]
    public async Task SpeaksKoreanInTheDark()
    {
        var (model, window) = Open(new RecordingSource("hey_jarvis_synth.wav"), "hey_jarvis");
        window.Close();
        UseLanguage("ko");
        window = new MainWindow(model) { RequestedThemeVariant = ThemeVariant.Dark };
        window.Show();
        model.Start();
        await WaitUntil("a word was heard", () => model.Detections.Count > 0);
        Assert.Equal("“hey jarvis” 감지", model.Title);
        Screenshot(window, "detected-ko");
    }

    [AvaloniaFact]
    public async Task ChangesTheLanguageWhileListening()
    {
        var (model, window) = Open(new RecordingSource("hey_jarvis_synth.wav"), "hey_jarvis");
        model.Start();
        await WaitUntil("a word was heard", () => model.Detections.Count > 0);

        var box = window.FindControl<ComboBox>("LanguageBox")!;
        Assert.Equal(["System language", "English", "한국어"], model.Languages.Select(item => item.Name));
        Assert.Same(model.Languages[0], box.SelectedItem);
        box.SelectedItem = model.Languages.Single(item => item.Code == "ko");
        Dispatcher.UIThread.RunJobs();
        var texts = Texts(window);
        Assert.Contains("중지", texts);
        Assert.Contains("언어 (Language)", texts);
        Assert.Contains("한국어", texts);
        Assert.DoesNotContain("Stop", texts);
        Assert.True(model.IsListening);
        window.FindControl<ScrollViewer>("Page")!.ScrollToEnd();
        Screenshot(window, "language-ko");

        // The next start uses it too, whatever the system's language is.
        model.Dispose();
        window.Close();
        Text.Language = null;
        (model, window) = Open(new RecordingSource("weather_synth.wav"));
        Assert.Contains("듣기 시작", Texts(window));

        model.Language = model.Languages[0];
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Start listening", Texts(window));
        Assert.Same(model.Languages[0], window.FindControl<ComboBox>("LanguageBox")!.SelectedItem);
        Assert.Contains("System language", Texts(window));

        static List<string?> Texts(Window window) =>
            [.. window.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text)];
    }

    [Theory]
    [InlineData("ko_KR.UTF-8", "ko")]
    [InlineData("ko", "ko")]
    [InlineData("en_GB@euro", "en")]
    [InlineData("kok_IN", null)]
    [InlineData("C.UTF-8", null)]
    [InlineData(null, null)]
    public void FindsTheSystemLanguage(string? locale, string? language) => Assert.Equal(language, SystemLanguage.Find(locale));

    [Fact]
    public void OnlyOneCanChangeTheFolder()
    {
        using var opened = new SemaphoreSlim(0);
        Assert.False(SingleInstance.AskToOpen(_folder.Path));
        using (var first = SingleInstance.TryTake(_folder.Path))
        {
            Assert.NotNull(first);
            Assert.Null(SingleInstance.TryTake(_folder.Path));
            first.ListenForOpen(() => opened.Release());
            Assert.True(SingleInstance.AskToOpen(_folder.Path));
            Assert.True(opened.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        }
        using var next = SingleInstance.TryTake(_folder.Path);
        Assert.NotNull(next);
    }

    /// <summary>See "ONNX Runtime" in linux/README.md.</summary>
    [Fact]
    public void OnnxRuntimeCannotSendUsageData()
    {
        var libraries = Directory.GetFiles(AppContext.BaseDirectory, "libonnxruntime.so", SearchOption.AllDirectories)
            .Where(path => path.Contains("linux")).ToList();
        Assert.NotEmpty(libraries);
        Assert.All(libraries, path => Assert.Equal(-1, File.ReadAllBytes(path).AsSpan().IndexOf("events.data.microsoft.com"u8)));
    }
}
