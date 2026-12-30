<p align="center">
  <img src="assets/mascot/banner.svg" alt="WakeDog. Say the word. It perks up.">
</p>

<p align="center">
  <b>An open-source wake word app for Android, Mac and Windows that listens on the device, not in the cloud.</b>
</p>

<p align="center">
  <a href="https://github.com/iCodePoet/wakedog/actions/workflows/android.yml"><img src="https://github.com/iCodePoet/wakedog/actions/workflows/android.yml/badge.svg?branch=main" alt="Android build status"></a>
</p>

<p align="center">
  <a href="https://github.com/iCodePoet/wakedog/releases">Download</a> ·
  <a href="#get-started">Get started</a> ·
  <a href="#make-your-own-word">Make your own word</a> ·
  <a href="#contributing">Contribute</a>
</p>

WakeDog waits for a word, the way "Hey Siri" or "Alexa" does, except that you choose the word. Use a ready-made [openWakeWord](https://github.com/dscripka/openWakeWord) model, or type your own word and train a model for it. Audio never leaves the device, and the internet is only used to download models.

## How it works

<table>
  <tr>
    <td align="center" width="33%"><img src="assets/mascot/wakedog-word.svg" width="180" alt="The puppy hears a word"></td>
    <td align="center" width="33%"><img src="assets/mascot/wakedog-listening.svg" width="180" alt="The puppy dozes with its ears down"></td>
    <td align="center" width="33%"><img src="assets/mascot/wakedog.svg" width="180" alt="The puppy lifts one ear"></td>
  </tr>
  <tr>
    <td align="center" valign="top"><b>1. Give it a word</b><br>Download one, or train your own</td>
    <td align="center" valign="top"><b>2. It dozes and listens</b><br>Even with the screen off, or the window closed on a computer</td>
    <td align="center" valign="top"><b>3. It perks up</b><br>You get a notification, with a vibration or a sound</td>
  </tr>
</table>

## The app

<p align="center">
  <img src="docs/images/app-ready.png" width="280" alt="WakeDog before listening, with a Start listening button and the hey jarvis word">
  &nbsp;&nbsp;&nbsp;
  <img src="docs/images/app-detected.png" width="280" alt="WakeDog after it detected hey jarvis, showing the score">
</p>

- **Ready-made words**: "hey jarvis", "alexa", "hey mycroft" and "hey rhasspy"
- **Your own words**: import any openWakeWord word model as an `.onnx` file
- **Tuning**: a live score and adjustable sensitivity for each word

> [!NOTE]
> This is an early preview. The automated tests use synthetic speech on an emulator. Accuracy with real voices through a phone's microphone, and battery usage, have not been measured yet. The Mac and Windows apps are newer still: they have no download yet, and you build them yourself.

## Get started

### Android

You need a phone with Android 8.0 or later.

1. Download the APK from [Releases](https://github.com/iCodePoet/wakedog/releases) and open it on the phone. Android asks you to allow installing apps from this source.
2. In the app, download a wake word.
3. Tap **Start listening** and say the word.

### Mac

You need a Mac with Apple silicon and macOS 14 or later. Follow the [Mac build instructions](macos/README.md#build-and-test).

### Windows

You need a PC with 64-bit Windows 10 (version 22H2) or Windows 11. Follow the [Windows build instructions](windows/README.md#build-and-test).

## Make your own word

Type a word, and the training tool speaks it in many synthetic voices and trains a model from them. You don't record anything, and you don't need a GPU.

```sh
cd training
python -m venv .venv && . .venv/bin/activate      # Windows: .venv\Scripts\activate
pip install -r requirements.txt
python -m wakedog_train "hey claude" --language en
```

Copy the `.onnx` file from `output/` to your phone or computer and import it in the app. The [training guide](training/README.md) covers Korean words, download size, training time and test results.

## What's in this repository

| Folder | Contents |
| --- | --- |
| [`android/`](android/) | The Android app and the detection engine, with build and release instructions |
| [`macos/`](macos/) | The Mac app and the same detection engine in Swift, with build instructions |
| [`windows/`](windows/) | The Windows app and the same detection engine in C#, with build instructions |
| [`training/`](training/) | The tool that builds a model from a word you type |
| [`spec/`](spec/) | The model and settings formats, model catalog and reference test scores shared by every platform |
| [`assets/mascot/`](assets/mascot/) | The WakeDog mascot and icons |

## Contributing

Issues and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md). Reports of how well WakeDog works on real phones with real voices are especially useful.

## License

- The code in this repository is under the [Apache License 2.0](LICENSE). See [NOTICE](NOTICE) for credits.
- The official openWakeWord models are under **CC BY-NC-SA 4.0 (non-commercial use only)**. They are not included in this repository or in the apps. The apps show their license first, then download them from where openWakeWord publishes them.
- Every word, including one you train yourself, also needs the two shared openWakeWord models, so treat it as non-commercial too. See [Model licenses](spec/README.md#model-licenses).
