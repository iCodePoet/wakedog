using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using License = WakeDog.Core.License;

namespace WakeDog;

public enum Phase
{
    Stopped,
    Starting,
    Listening,
    WaitingForMicrophone,
}

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Without a name, everything that is bound to this object is read again.</summary>
    protected void Changed(string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Changed(name);
    }
}

/// <summary>A word that is on this computer.</summary>
public sealed class WordItem(AppModel model, ModelManifest word) : Observable
{
    private WordScore? _score;

    public ModelManifest Word => word;
    public string DisplayName => word.DisplayName;
    public string LicenseLabel => word.License is { } license ? AppModel.LicenseLabel(license) : Text.Get("imported");
    public string ToggleName => Text.Get("word_on", word.DisplayName);
    public string DeleteQuestion => Text.Get("delete_question", word.DisplayName);

    public WordSetting Setting =>
        model.Settings.Word(word.Id) ?? new WordSetting { ModelId = word.Id, Enabled = false, Threshold = word.RecommendedThreshold };

    public bool Enabled
    {
        get => Setting.Enabled;
        set => Update(Setting with { Enabled = value });
    }

    public double Threshold => Setting.Threshold;

    /// <summary>To the right is more sensitive, which means a lower score is enough.</summary>
    public double Sensitivity
    {
        get => 1 - Threshold;
        set => Update(Setting with { Threshold = Math.Round(1 - value, 2) });
    }

    public string SensitivityText => Text.Get("sensitivity", Threshold);

    public WordScore? Score
    {
        get => _score;
        set
        {
            _score = value;
            Changed(nameof(RecentPeak));
            Changed(nameof(ScoreText));
        }
    }

    public double RecentPeak => _score?.RecentPeak ?? 0;
    public string ScoreText => _score is { } score ? Text.Get("score_now", score.Now, score.RecentPeak) : Text.Get("score_idle");

    /// <summary>What a screen reader calls this item.</summary>
    public override string ToString() => DisplayName;

    /// <summary>Shows the settings again after they changed elsewhere.</summary>
    public void Refresh() => Changed();

    private void Update(WordSetting setting)
    {
        if (setting == Setting) return;
        model.Update(settings => settings.With(setting));
        Changed();
    }
}

/// <summary>A word that can be downloaded, from the catalog or shared by someone.</summary>
public sealed class AvailableItem(ModelManifest word) : Observable
{
    private double? _progress;

    public ModelManifest Word => word;
    public string DisplayName => word.DisplayName;
    public string LicenseLabel => word.License is { } license ? AppModel.LicenseLabel(license) : "";
    public bool IsShared => word.Quality is not null;
    public string QualityText => word.Quality is { } quality ? AppModel.Describe(word, quality) : "";

    /// <summary>From 0 to 1, or null when it is not being downloaded.</summary>
    public double? Progress
    {
        get => _progress;
        set
        {
            Set(ref _progress, value);
            Changed(nameof(IsDownloading));
        }
    }

    public bool IsDownloading => _progress is not null;

    /// <summary>What a screen reader calls this item.</summary>
    public override string ToString() => DisplayName;

    /// <summary>Shows the texts again after the language changed.</summary>
    public void Refresh() => Changed();
}

/// <summary>A choice in the list of languages.</summary>
/// <param name="code">Null for the system's language.</param>
public sealed class LanguageItem(string? code) : Observable
{
    public string? Code => code;
    public string Name => code is null ? Text.Get("language_system") : Text.LanguageName(code);

    /// <summary>What a screen reader calls this item.</summary>
    public override string ToString() => Name;

    /// <summary>Shows the name again after the language changed.</summary>
    public void Refresh() => Changed();
}

public sealed record Detection(string DisplayName, float Score, DateTime Time)
{
    public string Details => string.Create(Text.Format, $"{Time:T} · {Score:0.00}");

    /// <summary>What a screen reader calls this item.</summary>
    public override string ToString() => $"{DisplayName} · {Details}";
}

/// <summary>Everything that the window and the icon in the notification area show. Use it on the UI thread.</summary>
public sealed class AppModel : Observable, IDisposable
{
    private const int MaxDetections = 50;

    private readonly string _folder;
    private readonly ModelStore _store;
    private readonly IMicrophoneSource _microphones;
    private readonly Action<Action> _onUiThread;
    private readonly UiTimer _highlightTimer;
    private readonly UiTimer _saveTimer;
    private ListeningSession? _session;

    private Phase _phase;
    private Detection? _highlighted;
    private string _microphoneName = "";
    private double _level;
    private double _processingMs;
    private bool _microphoneDenied;
    private string? _listeningError;
    private string? _message;
    private bool _isBusy;
    private bool _isImporting;
    private bool _isLoadingShared;
    private IReadOnlyList<ModelManifest>? _shared;

    /// <summary>A word was heard.</summary>
    public event Action<Detection>? Detected;

    /// <param name="onUiThread">Runs something on the UI thread a moment later, from any thread.</param>
    public AppModel(string folder, IMicrophoneSource microphones, Action<Action> onUiThread)
    {
        _folder = folder;
        LanguageChoice.Load(folder);
        _store = new ModelStore(folder, BuiltInCatalog);
        _microphones = microphones;
        _onUiThread = onUiThread;
        Settings = _store.LoadSettings();
        _highlightTimer = new UiTimer(TimeSpan.FromSeconds(3), onUiThread, () => Highlighted = null);
        // Moving a slider changes the settings many times a second.
        _saveTimer = new UiTimer(TimeSpan.FromSeconds(0.5), onUiThread, SaveSettings);
        RefreshWords();
    }

    /// <summary>The words that can be downloaded, from spec/catalog.json.</summary>
    public static Catalog BuiltInCatalog { get; } = ReadCatalog();

    private static Catalog ReadCatalog()
    {
        using var catalog = new StreamReader(typeof(AppModel).Assembly.GetManifestResourceStream("catalog.json")!);
        return Spec.ParseCatalog(catalog.ReadToEnd());
    }

    public static string LicenseLabel(License license) =>
        license.NonCommercial ? Text.Get("non_commercial", license.Id) : license.Id;

    /// <summary>Helps to decide whether to try a shared word.</summary>
    public static string Describe(ModelManifest word, Quality quality)
    {
        var grade = Text.Get(quality.Grade switch
        {
            "good" => "grade_good",
            "fair" => "grade_fair",
            "experimental" => "grade_experimental",
            _ => "grade_unmeasured",
        });
        List<string> parts = [word.Contributor is { } name ? Text.Get("shared_by", name, grade) : Text.Get("shared_by_others", grade)];
        if (quality is { Quiet: { } quiet, Noisy: { } noisy }) parts.Add(Text.Get("quality_heard", quiet * 100, noisy * 100));
        parts.Add(Text.Get("quality_alarms", quality.FalseAlarms, quality.SpeechHours));
        parts.Add(quality.RealVoices is { } real
            ? Text.Get("quality_real_voices", real.Heard, real.Said, real.People)
            : Text.Get("quality_no_real_voices"));
        return string.Join('\n', parts);
    }

    public Catalog Catalog => _store.Catalog;
    public WakeSettings Settings { get; private set; }

    public ObservableCollection<WordItem> Words { get; } = [];
    public ObservableCollection<AvailableItem> Available { get; } = [];

    /// <summary>Newest first.</summary>
    public ObservableCollection<Detection> Detections { get; } = [];

    // Language

    public IReadOnlyList<LanguageItem> Languages { get; } =
        [new LanguageItem(null), .. Text.Languages.Select(code => new LanguageItem(code))];

    /// <summary>The user's choice. Changing it changes every text at once.</summary>
    public LanguageItem Language
    {
        get => Languages.First(item => item.Code == Text.Language);
        set
        {
            // A list can say for a moment that nothing is selected.
            if (value is null || value.Code == Text.Language) return;
            try
            {
                LanguageChoice.Save(_folder, value.Code);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Message = error.Message;
            }
            foreach (var item in Languages) item.Refresh();
            foreach (var item in Words) item.Refresh();
            foreach (var item in Available) item.Refresh();
            // These never change by themselves, so the list only shows them again when they are replaced.
            for (var i = 0; i < Detections.Count; i++) Detections[i] = Detections[i] with { };
            Changed();
        }
    }

    // Listening

    public Phase Phase
    {
        get => _phase;
        private set
        {
            if (_phase == value) return;
            _phase = value;
            StatusChanged();
        }
    }

    /// <summary>The latest detection for a few seconds after it happened.</summary>
    public Detection? Highlighted
    {
        get => _highlighted;
        private set
        {
            _highlighted = value;
            if (value is null) _highlightTimer.Stop();
            else _highlightTimer.Restart();
            StatusChanged();
        }
    }

    public string PhaseTitle => Text.Get(Phase switch
    {
        Phase.Starting => "phase_starting",
        Phase.Listening => "phase_listening",
        Phase.WaitingForMicrophone => "phase_waiting",
        _ => "phase_stopped",
    });

    public string Title => Highlighted is { } detection ? Text.Get("detected", detection.DisplayName) : PhaseTitle;
    public bool IsHighlighted => Highlighted is not null;

    public string Subtitle
    {
        get
        {
            if (Highlighted is { } detection) return Text.Get("score", detection.Score);
            if (!IsStopped || CanStart) return "";
            return Text.Get(IsCommonReady && Words.Count > 0 ? "enable_a_word" : "download_first");
        }
    }

    public bool IsStopped => Phase == Phase.Stopped;
    public bool IsRunning => !IsStopped;
    public bool IsListening => Phase == Phase.Listening;
    public bool CanStart => IsCommonReady && EnabledWords.Count > 0;

    /// <summary>Loudness from 0 to 1.</summary>
    public double Level { get => _level; private set => Set(ref _level, value); }

    public string MicrophoneStatus => Text.Get("microphone_status", _microphoneName, _processingMs);
    public bool MicrophoneDenied { get => _microphoneDenied; private set => Set(ref _microphoneDenied, value); }

    /// <summary>Why listening ended by itself.</summary>
    public string? ListeningError
    {
        get => _listeningError;
        private set
        {
            Set(ref _listeningError, value);
            Changed(nameof(HasListeningError));
        }
    }

    public bool HasListeningError => ListeningError is not null;

    private IReadOnlyList<ModelManifest> EnabledWords =>
        [.. Words.Select(item => item.Word).Where(word => Settings.Word(word.Id)?.Enabled == true)];

    private void StatusChanged()
    {
        foreach (var name in new[]
        {
            nameof(Phase), nameof(PhaseTitle), nameof(Title), nameof(IsHighlighted), nameof(Subtitle),
            nameof(IsStopped), nameof(IsRunning), nameof(IsListening), nameof(CanStart),
        }) Changed(name);
    }

    public void Start()
    {
        if (!IsStopped || !CanStart) return;
        ListeningError = null;
        Phase = Phase.Starting;
        OpenSession();
    }

    public void Stop()
    {
        CloseSession();
        MicrophoneDenied = false;
        Phase = Phase.Stopped;
    }

    private void OpenSession()
    {
        CloseSession();
        ListeningSession? session = null;
        // Events of an older session can still be on their way, so each one says where it is from.
        session = new ListeningSession(_store, EnabledWords, Settings, _microphones, happened =>
            _onUiThread(() => { if (_session is not null && _session == session) Handle(happened); }));
        _session = session;
    }

    private void CloseSession()
    {
        _session?.Dispose();
        _session = null;
        ClearScores();
    }

    private void ClearScores()
    {
        Level = 0;
        foreach (var item in Words) item.Score = null;
    }

    private void Handle(ListeningEvent happened)
    {
        switch (happened)
        {
            case ListeningEvent.Listening listening:
                _microphoneName = listening.Microphone;
                MicrophoneDenied = false;
                Phase = Phase.Listening;
                break;
            case ListeningEvent.WaitingForMicrophone waiting:
                ClearScores();
                MicrophoneDenied = waiting.Denied;
                Phase = Phase.WaitingForMicrophone;
                break;
            case ListeningEvent.Heard { Result: var result }:
                Level = result.Level;
                _processingMs = result.ProcessingMs;
                Changed(nameof(MicrophoneStatus));
                foreach (var item in Words) item.Score = result.Scores.TryGetValue(item.Word.Id, out var score) ? score : null;
                foreach (var (id, score) in result.Detected) Detect(id, score);
                break;
            case ListeningEvent.Failed failed:
                Stop();
                ListeningError = Text.Get("listening_error", failed.Reason);
                break;
        }
    }

    private void Detect(string id, float score)
    {
        var name = Words.FirstOrDefault(item => item.Word.Id == id)?.DisplayName ?? id;
        var detection = new Detection(name, score, DateTime.Now);
        Detections.Insert(0, detection);
        if (Detections.Count > MaxDetections) Detections.RemoveAt(MaxDetections);
        Changed(nameof(HasNoDetections));
        Highlighted = detection;
        Detected?.Invoke(detection);
    }

    public bool HasNoDetections => Detections.Count == 0;

    // Words

    public bool IsCommonReady => _store.IsCommonReady;

    /// <summary>A download or an import is running.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            Set(ref _isBusy, value);
            Changed(nameof(CanDownload));
            Changed(nameof(CanImport));
        }
    }

    public bool CanDownload => !IsBusy;
    public bool CanImport => !IsBusy && IsCommonReady;
    public bool NeedsDownload => !IsCommonReady;
    public bool IsImporting { get => _isImporting; private set => Set(ref _isImporting, value); }

    /// <summary>The list of shared words is only fetched when the user asks for it.</summary>
    public bool CanLoadShared => _shared is null && !IsLoadingShared;

    public bool IsLoadingShared
    {
        get => _isLoadingShared;
        private set
        {
            Set(ref _isLoadingShared, value);
            Changed(nameof(CanLoadShared));
        }
    }

    public async Task LoadSharedAsync()
    {
        if (!CanLoadShared) return;
        IsLoadingShared = true;
        try
        {
            _shared = await _store.SharedWordsAsync();
            var before = Available.Count;
            RefreshWords();
            if (Available.Count == before) Message = Text.Get("shared_none");
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or UnsupportedFileException)
        {
            Message = Text.Get("shared_failed", error.Message);
        }
        finally
        {
            IsLoadingShared = false;
        }
    }

    /// <summary>The result of the last download, import or deletion, when there is something to say.</summary>
    public string? Message
    {
        get => _message;
        set
        {
            Set(ref _message, value);
            Changed(nameof(HasMessage));
        }
    }

    public bool HasMessage => Message is not null;

    /// <summary>Changes the settings, and restarts listening when other words are enabled now.</summary>
    public void Update(Func<WakeSettings, WakeSettings> change)
    {
        var before = EnabledWords;
        Settings = change(Settings);
        _saveTimer.Restart();
        if (_session is not null)
        {
            if (EnabledWords.SequenceEqual(before)) _session.Settings = Settings;
            else if (CanStart) OpenSession();
            else Stop();
        }
        StatusChanged();
    }

    private void SaveSettings()
    {
        _saveTimer.Stop();
        try
        {
            _store.Save(Settings);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Message = error.Message;
        }
    }

    public async Task DownloadAsync(AvailableItem item)
    {
        if (IsBusy) return;
        IsBusy = true;
        item.Progress = 0;
        try
        {
            await _store.DownloadAsync(item.Word, new Progress<double>(value => { if (item.IsDownloading) item.Progress = value; }));
            Add(item.Word);
        }
        catch (InvalidModelException error)
        {
            Message = Text.Get("download_failed", Text.Get("not_a_word_model", error.Message));
            RefreshWords();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException
            or UnauthorizedAccessException or ModelStoreException)
        {
            Message = Text.Get("download_failed", error.Message);
            // The shared models can be here even though the word is not.
            RefreshWords();
        }
        finally
        {
            item.Progress = null;
            IsBusy = false;
        }
    }

    public async Task ImportAsync(string path)
    {
        if (IsBusy) return;
        if (!IsCommonReady)
        {
            Message = Text.Get("import_needs_download");
            return;
        }
        IsBusy = IsImporting = true;
        try
        {
            var word = await Task.Run(() => _store.Import(path));
            Add(word);
            Message = Text.Get("import_done", word.DisplayName);
        }
        catch (InvalidModelException error)
        {
            Message = Text.Get("import_failed", Text.Get("not_a_word_model", error.Message));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ModelStoreException)
        {
            Message = Text.Get("import_failed", error.Message);
        }
        finally
        {
            IsBusy = IsImporting = false;
        }
    }

    private void Add(ModelManifest word)
    {
        RefreshWords();
        Update(settings => settings.With(new WordSetting { ModelId = word.Id, Threshold = word.RecommendedThreshold }));
        Words.FirstOrDefault(item => item.Word.Id == word.Id)?.Refresh();
    }

    public void Delete(WordItem item)
    {
        // Stop using the file before removing it.
        Update(settings => settings.Without(item.Word.Id));
        try
        {
            _store.Delete(item.Word.Id);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Message = error.Message;
        }
        RefreshWords();
    }

    /// <summary>Reads which words are installed. Items that stay keep their place in the window.</summary>
    private void RefreshWords()
    {
        Replace(Words, _store.Words(), item => item.Word, word => new WordItem(this, word));
        var ready = IsCommonReady;
        Replace(
            Available,
            [.. Catalog.Words.Concat(_shared ?? []).Where(word => !ready || Words.All(item => item.Word.Id != word.Id))],
            item => item.Word,
            word => new AvailableItem(word));
        foreach (var name in new[] { nameof(IsCommonReady), nameof(NeedsDownload), nameof(CanImport) }) Changed(name);
        StatusChanged();
    }

    private static void Replace<T>(
        ObservableCollection<T> items, IReadOnlyList<ModelManifest> words, Func<T, ModelManifest> wordOf, Func<ModelManifest, T> create)
    {
        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (!words.Contains(wordOf(items[i]))) items.RemoveAt(i);
        }
        for (var i = 0; i < words.Count; i++)
        {
            if (i >= items.Count || wordOf(items[i]) != words[i]) items.Insert(i, create(words[i]));
        }
    }

    public void Dispose()
    {
        CloseSession();
        _highlightTimer.Stop();
        if (_saveTimer.IsRunning) SaveSettings();
    }
}
