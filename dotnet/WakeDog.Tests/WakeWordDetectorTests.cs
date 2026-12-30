namespace WakeDog.Tests;

public sealed class WakeWordDetectorTests
{
    public WakeWordDetectorTests() => TestFiles.RequireModels();

    private static WakeWord Jarvis(double threshold = 0.5) => new(TestFiles.WordModel("hey_jarvis"), threshold, "hey jarvis");

    [Theory]
    [InlineData(1)]
    [InlineData(480)]
    [InlineData(5000)]
    [InlineData(1_000_000)]
    public void HearsTheWordOnceHoweverTheAudioIsCut(int packet)
    {
        using var detector = new WakeWordDetector(Jarvis());
        Assert.Empty(detector.Scores);
        var heard = TestFiles.Samples("hey_jarvis_synth.wav").Chunk(packet).SelectMany(samples => detector.Process(samples)).ToList();
        var detection = Assert.Single(heard);
        Assert.Equal("hey jarvis", detection.Word);
        Assert.InRange(detection.Score, 0.5f, 1);
        Assert.Contains("hey jarvis", detector.Scores);
    }

    [Fact]
    public void HearsNothingInOtherSpeechOrWithAStricterThreshold()
    {
        using var detector = new WakeWordDetector(Jarvis());
        Assert.Empty(detector.Process(TestFiles.Samples("weather_synth.wav")));
        using var strict = new WakeWordDetector(Jarvis(threshold: 0.9999));
        Assert.Empty(strict.Process(TestFiles.Samples("hey_jarvis_synth.wav")));
    }

    [Fact]
    public void ResetStartsOver()
    {
        using var detector = new WakeWordDetector(Jarvis());
        var first = detector.Process(TestFiles.Samples("hey_jarvis_synth.wav"));
        detector.Reset();
        Assert.Equal(first, detector.Process(TestFiles.Samples("hey_jarvis_synth.wav")));
    }

    [Fact]
    public void TellsWordsApart()
    {
        using var detector = new WakeWordDetector(new WakeWord(TestFiles.WordModel("alexa")), Jarvis());
        Assert.Equal("hey jarvis", Assert.Single(detector.Process(TestFiles.Samples("hey_jarvis_synth.wav"))).Word);
        Assert.Equal(["alexa_v0.1", "hey jarvis"], detector.Scores.Keys.Order());
    }

    [Fact]
    public void SaysWhatIsWrong()
    {
        Assert.Throws<ArgumentException>(() => new WakeWordDetector());
        Assert.Throws<ArgumentException>(() => new WakeWordDetector(Jarvis(), Jarvis()));
        Assert.Throws<ArgumentOutOfRangeException>(() => Jarvis(threshold: 0));
        Assert.Throws<FileNotFoundException>(() => new WakeWord("missing.onnx"));
        Assert.Throws<InvalidModelException>(() => new WakeWordDetector(new WakeWord([1, 2, 3], "broken")));
    }
}
