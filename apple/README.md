# WakeDog for Mac and iPhone

A Swift package that [the Mac app](../macos/) and [the iPhone app](../ios/) are built from. Its detection is also a library for other apps.

## Use it in your app

Runs your code when somebody says your wake word. It listens on the device, without the internet or an account.

> [!NOTE]
> The package is not published yet. Until then, the steps below do not work.

1. In Xcode, choose **File** > **Add Package Dependencies…**, enter `https://github.com/iCodePoet/wakedog` and add **WakeDog** to your app.
2. Drag your word model into the project, for example `my_word.onnx`.
3. In the target's **Info** tab, add **Privacy - Microphone Usage Description** with a text for the user. For a Mac app with the sandbox or the hardened runtime, also turn on **Audio Input** under **Signing & Capabilities**.
4. Listen:

   ```swift
   import WakeDog

   let model = Bundle.main.url(forResource: "my_word", withExtension: "onnx")!
   let listener = try WakeWordListener(WakeWord(model)) { detection in
       print("Heard \(detection.word)")
   }
   listener.start()
   ```

Keep the listener in a property, because it stops when nothing refers to it. [examples/apple](../examples/apple) is a complete app for iPhone, iPad and Mac with one short file of code.

You need a word model, an `.onnx` file for [openWakeWord](https://github.com/dscripka/openWakeWord). [Train one](../training/) by typing a word, or [take one that somebody shared](https://github.com/iCodePoet/wakedog-models). Each model has its own license, and openWakeWord's ready-made ones are for non-commercial use only. There is no word model in the package.

### Good to know

- **Threads**: use the listener on the main thread. Your code is called there too.
- **Recording after the word**: call `stop()` in your code for the word. When it returns, the microphone is free. Call `start()` when you are done.
- **Sensitivity**: `WakeWord(model, threshold: 0.4)` hears more, and also more that is not your word. `listener.scores` shows the live score of every word.
- **Several words**: `WakeWordListener(word1, word2) { … }`. `detection.word` tells you which one it was.
- **Problems**: `listener.state` says whether the user allowed the microphone and whether something else uses it. It is published, so SwiftUI can show it.
- **Your own audio**: add **WakeDogCore** instead of **WakeDog**. `WakeWordDetector` takes an `AVAudioPCMBuffer` or 16 kHz mono samples and leaves the microphone to you.
- **In the background on iPhone**: turn on the background mode **Audio** and start listening while your app is on screen. [These are the limits](../ios/README.md#listening-in-the-background).
- **Other sound on iPhone**: the listener sets the shared audio session to `playAndRecord`, mixed with other apps.

### What it needs

- iOS 17 or macOS 14, and Xcode 16
- **Macs need Apple silicon.** Microsoft's builds of ONNX Runtime 1.28.0 for the Mac do not include Intel. In a Mac app, set the build setting **Architectures** to `arm64`, or the release build does not link.

Your app then contains ONNX Runtime, and its license asks you to include the license text. The texts are next to the library, in `onnxruntime_macos.xcframework` and `onnxruntime_ios.xcframework`.

The automated tests use synthetic speech. How well a word works with real voices depends on its model, so try it with yours.

## What is where

- `Sources/WakeDogCore/`: the detection engine, and the library `WakeDogCore`
- `Sources/WakeDogMicrophone/`: the microphone of each platform
- `Sources/WakeDog/`: the library `WakeDog`
- `Sources/WakeDogUI/`: what only our apps need, such as the main screen, the [shared formats](../spec/README.md) and model storage
- `Sources/COnnxRuntime/`: the few ONNX Runtime calls that the engine needs, wrapped in C
- `Resources/`: the text of our apps in English and Korean

There are two `Package.swift` files for the same sources. The one here is for our apps and takes ONNX Runtime from `Frameworks/`. [The one at the top of the repository](../Package.swift) is for other apps, because Xcode only looks there, and it downloads ONNX Runtime from a release of this repository.

## Language

The apps use the language of the device if they are translated to it, and English otherwise. The user can choose another one at the bottom of the main screen. The choice is kept where the system settings keep the language of a single app, so both always agree. `AppLanguage.swift` makes the texts change at once. Without it, they would only change after a restart. On the iPhone, the questions about the microphone and notifications stay in the language of the device, also when the user chooses the language in the system settings.

## Test

You need Xcode 16 or later. On a Mac with Apple silicon:

```sh
scripts/fetch-models.sh                    # the models for the tests (non-commercial license, not in this repository)
scripts/fetch-onnxruntime-apple.sh macos   # the library that runs the models
cd apple
swift test
```

The [iOS workflow](../.github/workflows/ios.yml) runs the same tests in the iPhone simulator. `apple/check-package.sh` builds `examples/apple` with the package from the last commit.

## ONNX Runtime version

ONNX Runtime is the library that runs the models. Its official Mac and iPhone builds contain code that sends usage data to Microsoft in later versions. On the Mac this starts with 1.29, and it is on by default ([details](https://github.com/microsoft/onnxruntime/blob/main/docs/Privacy.md)). WakeDog therefore stays on 1.28.0, which does not contain that code, and `scripts/fetch-onnxruntime-apple.sh` fails if it finds the upload address in the library.

The script takes the Mac library from Microsoft's Python package on PyPI and the iPhone library from Microsoft's NuGet package, and checks their SHA-256. It keeps the library for one platform at a time, so run it again with `macos` or `ios` before you build the other app. Microsoft's download address for the Swift and CocoaPods packages had a certificate that did not match its name when this was written.

To move to a newer version, either build ONNX Runtime with `--no_telemetry`, or set `ORT_DISABLE_TELEMETRY=1` before the library starts and change that check.
