# Shared code for Mac and iPhone

A Swift package that [the Mac app](../macos/) and [the iPhone app](../ios/) are built from.

- `Sources/WakeDogCore/`: the detection engine, the [shared formats](../spec/README.md) and model storage
- `Sources/COnnxRuntime/`: the few ONNX Runtime calls that the engine needs, wrapped in C
- `Sources/WakeDogUI/`: the main screen, listening, the microphone of each platform and the notifications
- `Resources/`: the app text in English and Korean, which both apps copy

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

The [iOS workflow](../.github/workflows/ios.yml) runs the same tests in the iPhone simulator.

## ONNX Runtime version

ONNX Runtime is the library that runs the models. Its official Mac and iPhone builds contain code that sends usage data to Microsoft in later versions. On the Mac this starts with 1.29, and it is on by default ([details](https://github.com/microsoft/onnxruntime/blob/main/docs/Privacy.md)). WakeDog therefore stays on 1.28.0, which does not contain that code, and `scripts/fetch-onnxruntime-apple.sh` fails if it finds the upload address in the library.

The script takes the Mac library from Microsoft's Python package on PyPI and the iPhone library from Microsoft's NuGet package, and checks their SHA-256. It keeps the library for one platform at a time, so run it again with `macos` or `ios` before you build the other app. Microsoft's download address for the Swift and CocoaPods packages had a certificate that did not match its name when this was written.

To move to a newer version, either build ONNX Runtime with `--no_telemetry`, or set `ORT_DISABLE_TELEMETRY=1` before the library starts and change that check.
