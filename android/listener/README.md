# WakeDog for Android apps

Runs your code when somebody says your wake word. It listens on the device, without the internet or an account.

> [!NOTE]
> The package is not published yet. Until then, its name below does not work.

```kotlin
dependencies {
    implementation("io.github.icodepoet:wakedog:0.2.0")
}
```

```kotlin
// The model is in src/main/assets. Ask the user for the RECORD_AUDIO permission before start().
val listener = WakeWordListener(context, WakeWord.fromAsset(context, "my_word.onnx")) { detection ->
    Log.i("Example", "Heard ${detection.word}")
}
listener.start()
```

You need a word model, an `.onnx` file for [openWakeWord](https://github.com/dscripka/openWakeWord). [Train one](https://github.com/iCodePoet/wakedog/tree/main/training) by typing a word, or [take one that somebody shared](https://github.com/iCodePoet/wakedog-models). Each model has its own license, and openWakeWord's ready-made ones are for non-commercial use only. There is no word model in this library.

[examples/android](../../examples/android) is a complete app with one short file of code.

## Good to know

- **Threads**: use the listener on the main thread. Your code is called there too.
- **Recording after the word**: call `stop()` in the callback. When it returns, the microphone is free. Call `start()` when you are done.
- **Sensitivity**: `WakeWord.fromAsset(context, "my_word.onnx", threshold = 0.4f)` hears more, and also more that is not your word. `listener.scores` shows the live score of every word.
- **Several words**: `WakeWordListener(context, word1, word2) { … }`. `detection.word` tells you which one it was.
- **Models from elsewhere**: `WakeWord(file)` and `WakeWord(name, bytes)`.
- **Problems**: `listener.state` says whether another app has the microphone. It continues by itself once that is over.
- **Your own audio**: `WakeWordDetector` takes 16 kHz mono samples instead of using the microphone. For plain Kotlin and Java on a computer it is also available alone, as `io.github.icodepoet:wakedog-core`, together with `com.microsoft.onnxruntime:onnxruntime`.
- **When your app is not on screen**: Android only allows the microphone in a foreground service with a permanent notification. The library does not include one. [Ours](../app/src/main/kotlin/io/github/icodepoet/wakedog/listen/ListeningService.kt) shows how, and [these are the limits](../README.md#listening-with-the-screen-off).

## What it needs

- Android 8.0 (API 26) or later
- Kotlin 2.0 or later
- Room for ONNX Runtime and the shared models: about 13 MB more to download and 31 MB on a phone with a 64-bit ARM CPU. An APK for every CPU type is about 48 MB larger, so use app bundles or [`abiFilters`](https://developer.android.com/ndk/guides/abis#gc).

**Keep ONNX Runtime at 1.28.0.** From 1.29, its Android build sends usage data to Microsoft unless you [turn that off](../README.md#turning-off-onnx-runtime-usage-data).

The automated tests use synthetic speech. How well a word works with real voices depends on its model, so try it with yours.
