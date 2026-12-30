namespace WakeDog;

/// <summary>A word to listen for: an openWakeWord word model, and how sure WakeDog has to be that it was said.</summary>
public sealed class WakeWord
{
    /// <param name="path">The .onnx file. It is read right away.</param>
    /// <param name="threshold">The score from 0 to 1 that counts as heard. Lower is more sensitive.</param>
    /// <param name="name">What <see cref="WakeWordDetection.Word"/> says. By default the file name without ".onnx".</param>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public WakeWord(string path, double threshold = 0.5, string? name = null)
        : this(File.ReadAllBytes(path), name ?? Path.GetFileNameWithoutExtension(path), threshold)
    {
    }

    /// <param name="model">The contents of an .onnx file, for example from a resource in your app.</param>
    /// <param name="name">What <see cref="WakeWordDetection.Word"/> says.</param>
    /// <param name="threshold">The score from 0 to 1 that counts as heard. Lower is more sensitive.</param>
    public WakeWord(byte[] model, string name, double threshold = 0.5)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (threshold is not (> 0 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(threshold), threshold, "The threshold has to be above 0 and at most 1");
        Model = model;
        Name = name;
        Threshold = threshold;
    }

    public string Name { get; }
    public double Threshold { get; }
    internal byte[] Model { get; }
}

/// <summary>A word was heard.</summary>
/// <param name="Word">The <see cref="WakeWord.Name"/> of the word.</param>
/// <param name="Score">How sure WakeDog is, from 0 to 1.</param>
public readonly record struct WakeWordDetection(string Word, float Score);

/// <summary>The file is not a wake word model that WakeDog can run. The message says why.</summary>
public sealed class InvalidModelException(string message) : Exception(message);
