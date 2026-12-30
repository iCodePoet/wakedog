using WakeDog.Core;

namespace WakeDog.Tests;

public sealed class SpecTests
{
    [Fact]
    public void ReadsTheSharedCatalog()
    {
        Assert.Equal([CommonRole.Melspectrogram, CommonRole.Embedding], TestFiles.Catalog.Common.Files.Select(entry => entry.Role));
        Assert.Contains(TestFiles.Catalog.Words, word => word.Id == "hey_jarvis");
        Assert.All(TestFiles.Catalog.Words, word => Assert.True(word.License?.NonCommercial));
    }

    [Fact]
    public void FillsInMissingFieldsAndIgnoresUnknownOnes()
    {
        var settings = Spec.ParseSettings("""{"schemaVersion":1,"words":[{"modelId":"a"}],"later":true}""");
        Assert.Equal([new WordSetting { ModelId = "a", Enabled = true, Threshold = 0.5 }], settings.Words);
        Assert.Equal(1, settings.TriggerFrames);
        Assert.Equal(2000, settings.CooldownMs);
    }

    [Fact]
    public void WritesTheFieldNamesOfTheSpec()
    {
        var json = Spec.Serialize(TestFiles.Word("hey_jarvis"));
        foreach (var name in new[] { "schemaVersion", "displayName", "recommendedThreshold", "sha256", "sizeBytes", "nonCommercial" })
            Assert.Contains($"\"{name}\":", json);
        Assert.Equal(TestFiles.Word("hey_jarvis"), Spec.ParseManifest(json));
    }

    private static string Entry(string id, string more = "", string quality = """{"grade":"good","quiet":0.93,"noisy":0.85,"falseAlarms":1,"speechHours":3.1,"realVoices":null}""") => $$"""
        {"schemaVersion":1,"id":"{{id}}","displayName":"헤이 클로드","language":"ko","pipeline":"openwakeword-v1",
         "file":{"name":"a.onnx","sha256":"00","sizeBytes":5,"url":"https://example.com/a.onnx"},
         "license":{"id":"MIT","name":"MIT License"},"attribution":"Someone","quality":{{quality}}{{more}}}
        """;

    [Fact]
    public void ReadsTheListOfSharedWordsAndLeavesOutWhatItCannotUse()
    {
        var words = Spec.ParseSharedList($$"""
            {"schemaVersion":1,"later":true,"words":[
              {{Entry("good_one", more: ""","later":1""")}},
              {{Entry("good_one")}},
              {{Entry("../bad")}},
              {{Entry("newer").Replace("\"schemaVersion\":1", "\"schemaVersion\":2")}},
              {{Entry("huge").Replace("\"sizeBytes\":5", "\"sizeBytes\":999999999999")}},
              {{Entry("untested", quality: "null")}},
              {{Entry("no_author").Replace("\"Someone\"", "null")}},
              {{Entry("bad_name", more: ""","contributor":"not a name" """)}},
              {{Entry("named", more: ""","contributor":"octo-cat" """)}},
              7, null,
              {{Entry("tried", quality: """{"grade":"unmeasured","quiet":null,"noisy":null,"falseAlarms":0,"speechHours":1.8,"realVoices":{"people":2,"said":40,"heard":35}}""")}}
            ]}
            """);
        Assert.Equal(["good_one", "named", "tried"], words.Select(word => word.Id));
        Assert.Equal(new Quality { Grade = "good", Quiet = 0.93, Noisy = 0.85, FalseAlarms = 1, SpeechHours = 3.1 }, words[0].Quality);
        Assert.Equal(new RealVoices { People = 2, Said = 40, Heard = 35 }, words[2].Quality!.RealVoices);
        Assert.Equal("octo-cat", words[1].Contributor);
        Assert.Equal(words[0], Spec.ParseManifest(Spec.Serialize(words[0])));
        Assert.Throws<UnsupportedFileException>(() => Spec.ParseSharedList("""{"schemaVersion":2,"words":[]}"""));
        Assert.Throws<UnsupportedFileException>(() => Spec.ParseSharedList("<html>"));
    }

    [Theory]
    [InlineData("""{"schemaVersion":2}""")]
    [InlineData("""{"words":[]}""")]
    [InlineData("""{"schemaVersion":1,"words":null}""")]
    [InlineData("null")]
    [InlineData("")]
    public void RejectsSettingsItCannotUnderstand(string json) =>
        Assert.Throws<UnsupportedFileException>(() => Spec.ParseSettings(json));

    [Theory]
    [InlineData(1, "../evil")]
    [InlineData(2, "fine")]
    [InlineData(1, "Upper")]
    [InlineData(1, "")]
    [InlineData(1, "line\\n")]
    public void RejectsUnknownVersionsAndUnsafeIds(int version, string id) =>
        Assert.Throws<UnsupportedFileException>(() => Spec.ParseManifest($$$"""
            {"schemaVersion":{{{version}}},"id":"{{{id}}}","displayName":"x","pipeline":"openwakeword-v1",
             "file":{"name":"x.onnx","sha256":"","sizeBytes":1}}
            """));

    [Theory]
    [InlineData("Hey-Claude v2.onnx", "hey_claude_v2")]
    [InlineData("헤이 클로드.onnx", "model")]
    [InlineData("alexa.ONNX", "alexa_3")]
    [InlineData("con.onnx", "model_con")]
    public void IdsFromFileNames(string fileName, string id) =>
        Assert.Equal(id, Spec.IdFromFileName(fileName, new HashSet<string> { "alexa", "alexa_2" }));
}

public sealed class DetectionPolicyTests
{
    private static int[] Detections(DetectionPolicy policy, params float[] scores) =>
        [.. Enumerable.Range(0, scores.Length).Where(i => policy.Accept(scores[i], 0.5, i * 80))];

    [Fact]
    public void OneSpokenWordIsOneDetection() =>
        Assert.Equal([1], Detections(new DetectionPolicy(1, 2000), 0.1f, 0.6f, 0.9f, 0.9f, 0.2f));

    [Fact]
    public void DetectsAgainAfterTheCooldown() =>
        Assert.Equal([0, 2], Detections(new DetectionPolicy(1, 160), 0.9f, 0.9f, 0.9f, 0.9f));

    [Fact]
    public void ASingleSpikeIsIgnoredWhenMoreFramesAreRequired() =>
        Assert.Equal([3], Detections(new DetectionPolicy(2, 2000), 0.9f, 0.1f, 0.9f, 0.9f));

    [Fact]
    public void LoudnessGoesFrom0To1()
    {
        Assert.Equal(0, WordListener.Loudness([0, 0, 0]));
        Assert.Equal(1, WordListener.Loudness([short.MaxValue, -short.MaxValue]), 0.001);
        Assert.Equal(0, WordListener.Loudness([33, -33]), 0.01);
    }
}
