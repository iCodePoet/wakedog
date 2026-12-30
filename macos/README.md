# WakeDog for Mac

Runs on Macs with Apple silicon and macOS 14 or later.

- `Sources/WakeDogCore/`: the detection engine, the [shared formats](../spec/README.md) and model storage
- `Sources/COnnxRuntime/`: the few ONNX Runtime calls that the engine needs, wrapped in C
- `Sources/WakeDog/`: the window, the menu bar item, the microphone and the notifications

## Build and test

You need Xcode 16 or later.

```sh
scripts/fetch-models.sh              # download the models for the tests (non-commercial license, not in this repository)
scripts/fetch-onnxruntime-macos.sh   # download the library that runs the models
cd macos
swift test
scripts/build-app.sh                 # creates dist/WakeDog.app
open dist/WakeDog.app
```

`build-app.sh` signs the app ad hoc, which means without a developer certificate. macOS ties the microphone permission to the signature, so it asks again after every ad hoc rebuild. To avoid that, set `SIGN_IDENTITY` to the name of your own certificate. Such builds are for the Mac that built them. Sharing the app needs a Developer ID certificate and notarization by Apple, which are not set up yet.

## Listening

- WakeDog uses the default microphone from System Settings and follows it when it changes.
- It keeps listening when you close the window or the display turns off. The dog in the menu bar lifts an ear while it listens, and you can stop it there.
- It does not keep the Mac awake, and it cannot hear anything while the Mac is asleep. It continues after the Mac wakes up.
- It does not start by itself when you log in.

Models and settings are in `~/Library/Application Support/WakeDog`.

## ONNX Runtime version

ONNX Runtime is the library that runs the models. Its official Mac builds contain code that sends usage data to Microsoft from version 1.29 on, and it is on by default ([details](https://github.com/microsoft/onnxruntime/blob/main/docs/Privacy.md)). WakeDog therefore stays on 1.28.0, which does not contain that code, and `build-app.sh` fails if it finds the upload address in the library.

`scripts/fetch-onnxruntime-macos.sh` takes the library from Microsoft's Python package on PyPI and checks its SHA-256. Microsoft's download address for the Swift and CocoaPods packages had a certificate that did not match its name when this was written.

To move to a newer version, either build ONNX Runtime with `--no_telemetry`, or set `ORT_DISABLE_TELEMETRY=1` before the library starts and change that check.
