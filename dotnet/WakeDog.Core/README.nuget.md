# WakeDog.Core

Finds wake words in audio that your app already has, such as a call or a recording. To listen to the microphone, install [WakeDog](https://www.nuget.org/packages/WakeDog) instead.

```csharp
using WakeDog;

using var detector = new WakeWordDetector(new WakeWord("my_word.onnx"));

// Call this again and again with 16-bit samples of 16 kHz mono audio. Any number of them is fine.
foreach (var detection in detector.Process(samples))
    Console.WriteLine($"Heard {detection.Word}");
```

This package has only C# code. The library that runs the models has to come from somewhere else:

- the `WakeDog` package, which includes it for Windows and Linux
- or [Microsoft.ML.OnnxRuntime](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime), if your app already uses it. Read its [privacy notes](https://github.com/microsoft/onnxruntime/blob/main/docs/Privacy.md) first.

You also need a word model. The [WakeDog package](https://www.nuget.org/packages/WakeDog) explains where to get one.
