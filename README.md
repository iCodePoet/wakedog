# WakeDog

WakeDog listens for a wake word on your Android phone or Mac, using [openWakeWord](https://github.com/dscripka/openWakeWord) models. You choose the word: download a ready-made one, or type your own and train a model for it. Audio never leaves the device, and the internet is only used to download models.

> [!NOTE]
> This is an early Android preview. The app has only been tested automatically, with synthetic speech on an emulator. Accuracy with real voices through a phone's microphone, and battery usage, have not been measured yet. The Mac app is newer still: there is no download yet, and you build it yourself.

## Features

- Shows the word on screen and notifies you when it hears it, with a vibration on Android and a sound on the Mac
- Keeps listening with the screen off, or on the Mac with the window closed
- Live score and adjustable sensitivity for each word
- Downloads for "hey jarvis", "alexa", "hey mycroft" and "hey rhasspy"
- Imports any openWakeWord word model as an `.onnx` file
- A training tool that turns text into a model, without recording anything

## Getting started

1. Download the APK from [Releases](https://github.com/iCodePoet/wakedog/releases) and open it on a phone with Android 8.0 or later.
2. Download a wake word in the app and tap **Start listening**.

For a Mac with Apple silicon and macOS 14 or later, follow the [Mac build instructions](macos/README.md#build-and-test).

To make your own word, follow the [training guide](training/README.md), then import the `.onnx` file in the app.

## Repository layout

| Folder | Contents |
| --- | --- |
| [`android/`](android/) | The Android app and the detection engine, with build and release instructions |
| [`macos/`](macos/) | The Mac app and the same detection engine in Swift, with build instructions |
| [`spec/`](spec/) | The model and settings formats, model catalog and reference test scores shared by every platform |
| [`training/`](training/) | The tool that builds a model from a word you type |

## Contributing

Issues and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md). Reports of how well it works on real phones with real voices are especially useful.

## License

- The code in this repository is under the [Apache License 2.0](LICENSE). See [NOTICE](NOTICE) for credits.
- The official openWakeWord models are under **CC BY-NC-SA 4.0 (non-commercial use only)**. They are not included in this repository, in the APK or in the Mac app. The apps show their license first, then download them from where openWakeWord publishes them.
- Every word, including one you train yourself, also needs the two shared openWakeWord models, so treat it as non-commercial too. See [Model licenses](spec/README.md#model-licenses).
