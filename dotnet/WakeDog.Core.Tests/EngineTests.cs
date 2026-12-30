using System.Text.Json;
using WakeDog.Core;

namespace WakeDog.Tests;

/// <summary>Runs the real models. Get them with scripts/fetch-models.sh; without them these are skipped.</summary>
public sealed class EngineTests
{
    private sealed record Golden(int ChunkSamples, Dictionary<string, float[]> Scores);

    public EngineTests() => TestFiles.RequireModels();

    private static List<Dictionary<string, float>> Scores(WakeWordEngine engine, string wav)
    {
        var samples = TestFiles.Samples(wav);
        return [.. Enumerable.Range(0, samples.Length / WakeWordEngine.ChunkSamples).Select(chunk =>
            engine.Process(samples.AsSpan(chunk * WakeWordEngine.ChunkSamples, WakeWordEngine.ChunkSamples)))];
    }

    [Fact]
    public void ScoresMatchThePythonReference()
    {
        var json = File.ReadAllText(Path.Combine(TestFiles.Spec, "testdata", "golden_scores.json"));
        var golden = JsonSerializer.Deserialize<Golden>(json, JsonSerializerOptions.Web)!;
        Assert.Equal(WakeWordEngine.ChunkSamples, golden.ChunkSamples);
        Assert.NotEmpty(golden.Scores);
        using var engine = TestFiles.Engine("hey_jarvis");
        foreach (var (wav, expected) in golden.Scores)
        {
            engine.Reset();
            var actual = Scores(engine, wav);
            Assert.Equal(expected.Length, actual.Count);
            for (var i = 0; i < expected.Length; i++)
                Assert.True(Math.Abs(expected[i] - actual[i]["hey_jarvis"]) <= 0.001, $"{wav} chunk {i}: {expected[i]} and {actual[i]["hey_jarvis"]}");
        }
    }

    [Fact]
    public void WordsShareOneEngineWithoutChangingEachOther()
    {
        using var one = TestFiles.Engine("hey_jarvis");
        using var all = TestFiles.Engine("alexa", "hey_jarvis", "hey_mycroft", "hey_rhasspy");
        var alone = Scores(one, "hey_jarvis_synth.wav");
        var together = Scores(all, "hey_jarvis_synth.wav");
        Assert.Equal(alone.Select(scores => scores["hey_jarvis"]), together.Select(scores => scores["hey_jarvis"]));
        Assert.All(together, scores => Assert.True(scores["alexa"] < 0.5));
    }

    [Fact]
    public void CatalogWordModelsAreValid() =>
        Assert.All(TestFiles.Catalog.Words, word => WakeWordEngine.ValidateWordModel(TestFiles.WordModel(word.Id)));

    [Fact]
    public void OtherFilesAreRejected()
    {
        using var folder = new TemporaryFolder();
        File.WriteAllText(folder.File("text.onnx"), "hello");
        Assert.Throws<InvalidModelException>(() => WakeWordEngine.ValidateWordModel(folder.File("text.onnx")));
        Assert.Throws<InvalidModelException>(() =>
            WakeWordEngine.ValidateWordModel(Path.Combine(TestFiles.Spec, "models", "embedding_model.onnx")));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(480)]
    [InlineData(5000)]
    public void TheListenerDetectsTheWordOnceHoweverTheAudioIsCut(int packet)
    {
        ModelManifest[] words = [TestFiles.Word("hey_jarvis")];
        using var listener = new WordListener(TestFiles.Engine("hey_jarvis"), words, WakeSettings.Default);
        List<ChunkResult> results = [];
        foreach (var samples in TestFiles.Samples("hey_jarvis_synth.wav").Chunk(packet)) listener.Feed(samples, results.Add);

        Assert.Equal(55, results.Count);
        var detection = Assert.Single(results.SelectMany(result => result.Detected));
        Assert.Equal("hey_jarvis", detection.Id);
        Assert.InRange(detection.Score, 0.5f, 1);
        Assert.True(results[^10].Scores["hey_jarvis"].RecentPeak > 0.9, "The peak stays visible for a second");
    }

    [Fact]
    public void AStricterThresholdAppliesWhileListening()
    {
        var word = TestFiles.Word("hey_jarvis");
        using var listener = new WordListener(TestFiles.Engine("hey_jarvis"), [word], WakeSettings.Default);
        listener.Settings = WakeSettings.Default.With(new WordSetting { ModelId = word.Id, Threshold = 0.999 });
        var detected = 0;
        listener.Feed(TestFiles.Samples("hey_jarvis_synth.wav"), result => detected += result.Detected.Count);
        Assert.Equal(0, detected);
    }
}
