using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using License = WakeDog.Core.License;

namespace WakeDog;

internal enum Phase
{
    Stopped,
    Starting,
    Listening,
    WaitingForMicrophone,
}

internal abstract class Observable : INotifyPropertyChanged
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
internal sealed class WordItem(AppModel model, ModelManifest word) : Observable
{
    private WordScore? _score;

    public ModelManifest Word => word;
    public string DisplayName => word.DisplayName;
    public string LicenseLabel => word.License is { } license ? AppModel.LicenseLabel(license) : Text.Get("imported");
    public string ToggleName => Text.Get("word_on", word.DisplayName);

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

/// <summary>A word from the catalog that can be downloaded.</summary>
internal sealed class AvailableItem(ModelManifest word) : Observable
{
    private double? _progress;

    public ModelManifest Word => word;
    public string DisplayName => word.DisplayName;
    public string LicenseLabel => word.License is { } license ? AppModel.LicenseLabel(license) : "";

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
}

internal sealed record Detection(string DisplayName, float Score, DateTime Time)
{
    public string Details => $"{Time:T} · {Score:0.00}";

    /// <summary>What a screen reader calls this item.</summary>
    public override string ToString() => $"{DisplayName} · {Details}";
}

/// <summary>Everything that the window and the icon in the notification area show. Use it on the UI thread.</summary>
internal sealed class AppModel : Observable, IDisposable
{
    private const int MaxDetections = 50;

    private readonly ModelStore _store;
    private readonly IMicrophoneSource _microphones;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _highlightTimer;
    private readonly DispatcherTimer _saveTimer;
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

    /// <summary>A word was heard.</summary>
    public event Action<Detection>? Detected;

    public AppModel(string folder, IMicrophoneSource microphones)
    {
        using var catalog = new StreamReader(typeof(AppModel).Assembly.GetManifestResourceStream("catalog.json")!);
        _store = new ModelStore(folder, Spec.ParseCatalog(catalog.ReadToEnd()));
        _microphones = microphones;
        Settings = _store.LoadSettings();
        _highlightTimer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher) { Interval = TimeSpan.FromSeconds(3) };
        _highlightTimer.Tick += (_, _) => Highlighted = null;
        // Moving a slider changes the settings many times a second.
        _saveTimer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher) { Interval = TimeSpan.FromSeconds(0.5) };
        _saveTimer.Tick += (_, _) => SaveSettings();
        RefreshWords();
    }

    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WakeDog");

    public static string LicenseLabel(License license) =>
        license.NonCommercial ? Text.Get("non_commercial", license.Id) : license.Id;

    public Catalog Catalog => _store.Catalog;
    public WakeSettings Settings { get; private set; }

    public ObservableCollection<WordItem> Words { get; } = [];
    public ObservableCollection<AvailableItem> Available { get; } = [];

    /// <summary>Newest first.</summary>
    public ObservableCollection<Detection> Detections { get; } = [];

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
            _highlightTimer.Stop();
            _highlighted = value;
            if (value is not null) _highlightTimer.Start();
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
            _dispatcher.BeginInvoke(() => { if (_session is not null && _session == session) Handle(happened); }));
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
        _saveTimer.Stop();
        _saveTimer.Start();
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
            [.. Catalog.Words.Where(word => !ready || Words.All(item => item.Word.Id != word.Id))],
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
        if (_saveTimer.IsEnabled) SaveSettings();
    }
}
