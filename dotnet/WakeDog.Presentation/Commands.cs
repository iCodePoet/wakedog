using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WakeDog;

/// <summary>What is different on Windows and Linux.</summary>
/// <param name="TryTakeFolder">Null when an open window has the models and settings.</param>
/// <param name="OpenMicrophones">Finds the microphone of this system.</param>
/// <param name="MicrophoneDenied">What to do when the system does not allow the microphone.</param>
/// <param name="Output">The handle of the standard output.</param>
internal sealed record CommandSystem(
    Func<IDisposable?> TryTakeFolder, Func<IMicrophoneSource> OpenMicrophones, string MicrophoneDenied, nint Output);

/// <summary>What `wakedog` does in a terminal, for computers without a display and for scripts.</summary>
internal sealed class Commands(string folder, CommandSystem system)
{
    private const int Done = 0, Failed = 1, WrongUsage = 2;

    public int Run(string[] arguments)
    {
        try
        {
            return arguments switch
            {
                ["listen"] => Listen(showScores: false),
                ["listen", "--scores"] => Listen(showScores: true),
                ["words"] => ListWords(),
                ["shared"] => ListShared(),
                ["download", var word] => Change(store => Download(store, word, accepted: false)),
                ["download", var word, "--accept-license"] => Change(store => Download(store, word, accepted: true)),
                ["import", var file] => Change(store => Add(store, store.Import(file))),
                ["set", var word, var value] => Change(store => Set(store, word, value)),
                ["delete", var word] => Change(store => Delete(store, word)),
                ["language"] => ListLanguages(),
                ["language", var language] => Change(_ => SetLanguage(language)),
                ["--version"] => Say($"WakeDog {Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3)}"),
                ["--help" or "-h" or "help"] => Say(Text.Get("cli_usage")),
                _ => Complain(Text.Get("cli_usage"), WrongUsage),
            };
        }
        catch (InvalidModelException error)
        {
            return Complain(Text.Get("import_failed", Text.Get("not_a_word_model", error.Message)));
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException
            or UnauthorizedAccessException or ModelStoreException or UnsupportedFileException)
        {
            return Complain(error.Message);
        }
    }

    private static int Say(string text)
    {
        Console.Out.WriteLine(text);
        return Done;
    }

    private static int Complain(string text, int code = Failed)
    {
        Console.Error.WriteLine(text);
        return code;
    }

    /// <summary>For reading. Another WakeDog may be using the folder.</summary>
    private ModelStore OpenStore() => new(folder, AppModel.BuiltInCatalog, cleanUp: false);

    /// <summary>An open window would overwrite the change, so it has to be made there.</summary>
    private int Change(Func<ModelStore, int> change)
    {
        using var instance = system.TryTakeFolder();
        return instance is null ? Complain(Text.Get("cli_in_use")) : change(new ModelStore(folder, AppModel.BuiltInCatalog));
    }

    private static ModelManifest? Find(IEnumerable<ModelManifest> words, string name) =>
        words.FirstOrDefault(word => word.Id == name || word.DisplayName == name);

    // Words

    private int ListWords()
    {
        var store = OpenStore();
        var settings = store.LoadSettings();
        var words = store.Words();
        var available = store.Catalog.Words.ExceptBy(words.Select(word => word.Id), word => word.Id).ToList();
        Say(Text.Get("cli_installed"));
        if (words.Count == 0) Say($"  {Text.Get("cli_none")}");
        foreach (var word in words) Say($"  {word.Id,-20} {Describe(settings.Word(word.Id))}");
        if (available.Count == 0) return Done;
        Say(Text.Get("cli_available"));
        foreach (var word in available) Say($"  {word.Id,-20} {(word.License is { } license ? AppModel.LicenseLabel(license) : "")}");
        return Done;
    }

    private int ListShared()
    {
        foreach (var word in OpenStore().SharedWordsAsync().GetAwaiter().GetResult())
        {
            Say($"{word.Id}  {word.DisplayName}");
            Say($"  {AppModel.Describe(word, word.Quality!).ReplaceLineEndings("\n  ")}");
        }
        return Say(Text.Get("cli_shared_hint"));
    }

    private static string Describe(WordSetting? setting) =>
        setting is { Enabled: true } ? Text.Get("cli_on", setting.Threshold) : Text.Get("cli_off");

    private static int Download(ModelStore store, string name, bool accepted)
    {
        var found = Find(store.Catalog.Words, name) ?? Find(store.SharedWordsAsync().GetAwaiter().GetResult(), name);
        if (found is not { } word) return Complain(Text.Get("cli_unknown_word", name));
        var license = word.License!; // Every word that can be downloaded has one.
        Console.Error.WriteLine(Text.Get("license_title", word.DisplayName));
        Console.Error.WriteLine($"{license.Name} ({license.Id})");
        if (license.Url is not null) Console.Error.WriteLine(license.Url);
        if (license.NonCommercial) Console.Error.WriteLine(Text.Get("license_non_commercial"));
        if (word.Quality is { } quality) Console.Error.WriteLine(AppModel.Describe(word, quality));
        Console.Error.WriteLine(Text.Get("license_attribution", word.Attribution!));
        if (!accepted)
        {
            if (Console.IsInputRedirected) return Complain(Text.Get("cli_accept_flag"));
            Console.Error.Write(Text.Get("cli_accept_question"));
            if (Console.ReadLine()?.Trim().ToLowerInvariant() is not ("y" or "yes")) return Failed;
        }
        try
        {
            store.DownloadAsync(word).GetAwaiter().GetResult();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ModelStoreException)
        {
            return Complain(Text.Get("download_failed", error.Message));
        }
        return Add(store, word);
    }

    private static int Add(ModelStore store, ModelManifest word)
    {
        store.Save(store.LoadSettings().With(new WordSetting { ModelId = word.Id, Threshold = word.RecommendedThreshold }));
        return Say(Text.Get("import_done", word.Id));
    }

    private static int Set(ModelStore store, string name, string value)
    {
        if (Find(store.Words(), name) is not { } word) return Complain(Text.Get("cli_unknown_word", name));
        var settings = store.LoadSettings();
        var setting = settings.Word(word.Id) ?? new WordSetting { ModelId = word.Id, Enabled = false, Threshold = word.RecommendedThreshold };
        if (value is "on" or "off") setting = setting with { Enabled = value == "on" };
        else if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var threshold) && threshold is >= 0.05 and <= 0.95)
            setting = setting with { Threshold = threshold };
        else return Complain(Text.Get("cli_usage"), WrongUsage);
        store.Save(settings.With(setting));
        return Say($"{word.Id}: {Describe(setting)}");
    }

    private static int Delete(ModelStore store, string name)
    {
        if (Find(store.Words(), name) is not { } word) return Complain(Text.Get("cli_unknown_word", name));
        store.Save(store.LoadSettings().Without(word.Id));
        store.Delete(word.Id);
        return Say(Text.Get("cli_deleted", word.Id));
    }

    // Language

    private static int ListLanguages()
    {
        foreach (var (code, name) in Text.Languages.Select(code => (code, Text.LanguageName(code))).Prepend(("system", Text.Get("language_system"))))
            Say($"{(code == (Text.Language ?? "system") ? '*' : ' ')} {code,-8} {name}");
        return Done;
    }

    private int SetLanguage(string language)
    {
        if (language != "system" && !Text.Languages.Contains(language))
        {
            Complain(Text.Get("cli_unknown_language", language));
            return WrongUsage;
        }
        LanguageChoice.Save(folder, language == "system" ? null : language);
        return ListLanguages();
    }

    // Listening

    /// <summary>Runs until it is interrupted. Detections go to the output and everything else to the error output.</summary>
    private int Listen(bool showScores)
    {
        var store = OpenStore();
        var settings = store.LoadSettings();
        var words = store.Words().Where(word => settings.Word(word.Id)?.Enabled == true).ToList();
        if (words.Count == 0) return Complain(Text.Get("cli_no_words"), WrongUsage);

        var end = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Interrupt(PosixSignalContext signal)
        {
            signal.Cancel = true;
            end.TrySetResult(Done);
        }
        using var interrupted = PosixSignalRegistration.Create(PosixSignal.SIGINT, Interrupt);
        using var terminated = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Interrupt);

        // Console.Out hides that the program that reads the output has ended.
        using var output = new FileStream(new SafeFileHandle(system.Output, ownsHandle: false), FileAccess.Write, bufferSize: 0);
        var microphones = system.OpenMicrophones();
        using var microphonesEnd = microphones as IDisposable;
        var waiting = false;
        using var session = new ListeningSession(store, words, settings, microphones, happened =>
        {
            switch (happened)
            {
                case ListeningEvent.Listening listening:
                    waiting = false;
                    Console.Error.WriteLine(Text.Get("cli_listening", listening.Microphone, string.Join(", ", words.Select(word => word.Id))));
                    break;
                case ListeningEvent.WaitingForMicrophone waitingFor:
                    // It tries again every few seconds. Say it once.
                    if (!waiting) Console.Error.WriteLine(waitingFor.Denied ? system.MicrophoneDenied : Text.Get("phase_waiting"));
                    waiting = true;
                    break;
                case ListeningEvent.Heard { Result: var result }:
                    if (showScores) ShowScores(result);
                    foreach (var (id, score) in result.Detected)
                    {
                        var line = string.Create(CultureInfo.InvariantCulture, $"{DateTimeOffset.Now:yyyy-MM-ddTHH:mm:sszzz} {id} {score:0.00}\n");
                        if (showScores) Console.Error.WriteLine();
                        try
                        {
                            output.Write(Encoding.UTF8.GetBytes(line));
                        }
                        catch (IOException)
                        {
                            end.TrySetResult(Failed);
                        }
                    }
                    break;
                case ListeningEvent.Failed failed:
                    Complain(Text.Get("listening_error", failed.Reason));
                    end.TrySetResult(Failed);
                    break;
            }
        });
        return end.Task.GetAwaiter().GetResult();
    }

    /// <summary>One line that is written over again and again.</summary>
    private static void ShowScores(ChunkResult result) => Console.Error.Write(
        $"\r{string.Join("  ", result.Scores.Select(entry => $"{entry.Key} {entry.Value.Now:0.00} ({entry.Value.RecentPeak:0.00})"))}  mic {new string('#', (int)(result.Level * 20)),-20}");
}
