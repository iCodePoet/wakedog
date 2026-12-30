# WakeDog

Runs your code when somebody says your wake word. It listens on the device, without the internet or an account, on Windows and Linux.

```csharp
using WakeDog;

using var listener = new WakeWordListener(new WakeWord("my_word.onnx"));
listener.Detected += detection => Console.WriteLine($"Heard {detection.Word}");
listener.Start();

Console.ReadLine();
```

You need a word model, an `.onnx` file for [openWakeWord](https://github.com/dscripka/openWakeWord). [Train one](https://github.com/iCodePoet/wakedog/tree/main/training) by typing a word, or [take one that somebody shared](https://github.com/iCodePoet/wakedog-models). Each model has its own license, and openWakeWord's ready-made ones are for non-commercial use only. There is no word model in this package.

## Good to know

- **Threads**: in WPF, WinForms and Avalonia, call `Start()` on the UI thread and the events arrive there. In a console app or a service, they arrive on a background thread.
- **Recording after the word**: call `Stop()` in the event. When it returns, the microphone is free. Call `Start()` when you are done.
- **Sensitivity**: `new WakeWord("my_word.onnx", threshold: 0.4)` hears more, and also more that is not your word. `listener.Scores` shows the live score of every word.
- **Several words**: `new WakeWordListener(word1, word2)`. `detection.Word` tells you which one it was.
- **Problems**: `listener.State` says whether a microphone is missing or blocked. It tries again by itself every few seconds.
- **Your own audio**: `WakeWordDetector` takes 16 kHz mono samples instead of using the microphone.

## What it needs

- .NET 10
- **Windows**: 64-bit Windows 10 or 11 on Intel or AMD, and the [Microsoft Visual C++ Redistributable](https://aka.ms/vc14/vc_redist.x64.exe), which many PCs already have
- **Linux**: x64 or arm64 with glibc 2.27 or later, and PipeWire, PulseAudio or ALSA

The automated tests use synthetic speech. How well a word works with real voices depends on its model, so try it with yours.

This is an unofficial port of openWakeWord. It includes ONNX Runtime by Microsoft (MIT License) in builds that do not send usage data. The licenses are in the package.
