using System.Runtime.InteropServices;
using WakeDog.Core;

namespace WakeDog.Tests;

/// <summary>The shared reference files in spec/ and the models from scripts/fetch-models.sh.</summary>
internal static class TestFiles
{
    public static string Repository { get; } = FindRepository();
    public static string Spec { get; } = Path.Combine(Repository, "spec");
    public static string Models { get; } =
        Environment.GetEnvironmentVariable("WAKEDOG_MODELS_DIR") is { Length: > 0 } folder ? folder : Path.Combine(Repository, ".models");

    public static Catalog Catalog { get; } = Core.Spec.ParseCatalog(File.ReadAllText(Path.Combine(Spec, "catalog.json")));

    private static string FindRepository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "spec", "catalog.json"))) folder = folder.Parent;
        return folder?.FullName ?? throw new DirectoryNotFoundException("The tests have to run inside the repository");
    }

    public static short[] Samples(string wav) =>
        MemoryMarshal.Cast<byte, short>(File.ReadAllBytes(Path.Combine(Spec, "testdata", wav)).AsSpan(44)).ToArray();

    /// <summary>Skips the test when the models are missing, except in CI, where that is an error.</summary>
    public static void RequireModels()
    {
        var present = File.Exists(Path.Combine(Models, "melspectrogram.onnx"));
        if (Environment.GetEnvironmentVariable("CI") is { Length: > 0 }) Assert.True(present, $"Models are missing in {Models}");
        Assert.SkipUnless(present, "Run scripts/fetch-models.sh first");
    }

    public static ModelManifest Word(string id) => Catalog.Words.Single(word => word.Id == id);

    public static string WordModel(string id) => Path.Combine(Models, Word(id).File.Name);

    public static WakeWordEngine Engine(params string[] ids) => new(
        Path.Combine(Models, "melspectrogram.onnx"),
        Path.Combine(Models, "embedding_model.onnx"),
        ids.ToDictionary(id => id, WordModel));

    /// <summary>A store in a new folder that already has the shared models and these words.</summary>
    public static ModelStore Store(string folder, params string[] ids)
    {
        var store = new ModelStore(folder, Catalog);
        foreach (var entry in Catalog.Common.Files)
            File.Copy(Path.Combine(Models, entry.File.Name), store.CommonModel(entry.Role));
        foreach (var id in ids)
        {
            File.Copy(WordModel(id), store.WordModel(id));
            File.WriteAllText(Path.ChangeExtension(store.WordModel(id), ".json"), Core.Spec.Serialize(Word(id)));
        }
        return store;
    }
}

/// <summary>A folder that is deleted after the test.</summary>
internal sealed class TemporaryFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("wakedog-test-").FullName;

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        // A listening thread that is just stopping can still have a model open.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Delete(Path, recursive: true);
                return;
            }
            catch (Exception error) when (attempt < 50 && error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }
}

/// <summary>A microphone that plays a recording again and again, at normal speed or faster.</summary>
internal sealed class RecordingSource(string wav, double speed = 1) : IMicrophoneSource
{
    private readonly short[] _samples = TestFiles.Samples(wav);
    private int _opened;

    public int Opened => Volatile.Read(ref _opened);
    public volatile string? DeviceId = "recording";
    public volatile bool Denied;

    /// <summary>The microphone stays open but no audio arrives, as can happen after the computer slept.</summary>
    public volatile bool Stalled;

    public string? DefaultDeviceId => DeviceId;

    public IMicrophone Open(Action<short[]> onSamples)
    {
        if (Denied) throw new MicrophoneDeniedException();
        var microphone = new Recording(this, DeviceId ?? throw new InvalidOperationException("No microphone"), onSamples);
        Interlocked.Increment(ref _opened);
        return microphone;
    }

    private sealed class Recording : IMicrophone
    {
        // Not a divisor of a chunk, just like a real microphone.
        private const int PacketSamples = 480;

        private readonly CancellationTokenSource _stop = new();

        public string DeviceId { get; }
        public string DeviceName => "Test recording";

        public Recording(RecordingSource source, string id, Action<short[]> onSamples)
        {
            DeviceId = id;
            new Thread(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (long packet = 0; !_stop.IsCancellationRequested; packet++)
                {
                    var due = packet * PacketSamples * 1000.0 / WakeWordEngine.SampleRate / source.Speed;
                    var wait = due - clock.Elapsed.TotalMilliseconds;
                    if (wait > 1) _stop.Token.WaitHandle.WaitOne((int)wait);
                    if (source.Stalled || _stop.IsCancellationRequested) continue;
                    var samples = new short[PacketSamples];
                    for (var i = 0; i < samples.Length; i++)
                        samples[i] = source._samples[(packet * PacketSamples + i) % source._samples.Length];
                    onSamples(samples);
                }
            }) { IsBackground = true }.Start();
        }

        public void Dispose() => _stop.Cancel();
    }

    private double Speed => speed;
}
