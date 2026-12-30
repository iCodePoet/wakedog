<p align="center">
  <img src="assets/mascot/banner.svg" alt="WakeDog. Say the word. It perks up.">
</p>

<p align="center">
  <b>An unofficial port of <a href="https://github.com/dscripka/openWakeWord">openWakeWord</a> to Android, macOS, iOS, Windows and Linux</b><br>
  It listens for your word on the device, not in the cloud.
</p>

<p align="center">
  <a href="https://github.com/iCodePoet/wakedog/actions/workflows/android.yml?query=branch%3Amain"><img src="https://github.com/iCodePoet/wakedog/actions/workflows/android.yml/badge.svg?branch=main" alt="Android build status"></a>
  <a href="https://github.com/iCodePoet/wakedog/actions/workflows/macos.yml?query=branch%3Amain"><img src="https://github.com/iCodePoet/wakedog/actions/workflows/macos.yml/badge.svg?branch=main" alt="macOS build status"></a>
  <a href="https://github.com/iCodePoet/wakedog/actions/workflows/windows.yml?query=branch%3Amain"><img src="https://github.com/iCodePoet/wakedog/actions/workflows/windows.yml/badge.svg?branch=main" alt="Windows build status"></a>
  <a href="https://github.com/iCodePoet/wakedog/actions/workflows/linux.yml?query=branch%3Amain"><img src="https://github.com/iCodePoet/wakedog/actions/workflows/linux.yml/badge.svg?branch=main" alt="Linux build status"></a>
  <a href="https://github.com/iCodePoet/wakedog/actions/workflows/ios.yml?query=branch%3Amain"><img src="https://github.com/iCodePoet/wakedog/actions/workflows/ios.yml/badge.svg?branch=main" alt="iOS build status"></a>
  <br>
  <a href="https://github.com/iCodePoet/wakedog/releases"><img src="https://img.shields.io/github/v/release/iCodePoet/wakedog?include_prereleases&amp;label=release" alt="Latest release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/code-Apache_2.0-blue" alt="Code license: Apache 2.0"></a>
  <a href="CONTRIBUTING.md"><img src="https://img.shields.io/badge/PRs-welcome-brightgreen" alt="Pull requests welcome"></a>
</p>

<p align="center">
  <a href="https://github.com/iCodePoet/wakedog/releases">Download</a> ·
  <a href="#platforms">Platforms</a> ·
  <a href="#get-started">Get started</a> ·
  <a href="#built-on-openwakeword">Built on openWakeWord</a> ·
  <a href="#make-your-own-word">Make your own word</a> ·
  <a href="#use-it-in-your-own-app">Use it in your app</a> ·
  <a href="https://github.com/iCodePoet/wakedog-models">Shared words</a> ·
  <a href="#questions-and-answers">Questions</a> ·
  <a href="https://icodepoet.github.io/wakedog/">Website</a>
</p>

WakeDog is free, open source and offline wake word detection. It waits for a word, the way "Hey Siri" or "Alexa" does, except that you choose the word. Use a ready-made one, or type your own and train a model for it. Audio never leaves the device, and the internet is only used to download models.

The detection comes from [openWakeWord](https://github.com/dscripka/openWakeWord), a Python framework by [David Scripka](https://github.com/dscripka). WakeDog rewrites that part for each platform and puts an app around it, so you can use openWakeWord models without Python.

## Platforms

| Platform | Status | You need | How to get it | Keeps listening |
| --- | --- | --- | --- | --- |
| **Android** | ✅ Preview | Android 8.0 or later | [Download the APK](https://github.com/iCodePoet/wakedog/releases) | With the screen off |
| **macOS** | 🧪 Early version | Apple silicon, macOS 14 or later | [Build it yourself](macos/README.md#build-and-test) | With the window closed or the display off, but not while the Mac sleeps |
| **Windows** | 🧪 Early version | 64-bit Windows 10 (22H2) or 11, Intel or AMD | [Build it yourself](windows/README.md#build-and-test) | With the window closed or the display off, but not while the PC sleeps |
| **Linux** | 🧪 Early version | 64-bit PC or ARM computer such as a Raspberry Pi 4 or 5, with or without a display | [Build it yourself](linux/README.md#build-and-test) | In the background, but not while the computer sleeps |
| **iOS** | 🧪 Early version | iPhone with iOS 17 or later, and a Mac with Xcode | [Build it yourself](ios/README.md#run-it-on-your-iphone) | With the screen off, but [phone calls pause it](ios/README.md#listening-in-the-background) |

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
    <td align="center" valign="top"><b>3. It perks up</b><br>You get a notification</td>
  </tr>
</table>

## The app

<p align="center">
  <img src="docs/images/app-ready.png" width="280" alt="WakeDog before listening, with a Start listening button and the hey jarvis word">
  &nbsp;&nbsp;&nbsp;
  <img src="docs/images/app-detected.png" width="280" alt="WakeDog after it detected hey jarvis, showing the score">
</p>

- **Ready-made words**: "hey jarvis", "alexa", "hey mycroft" and "hey rhasspy"
- **Shared words**: pick from words that [other people made](https://github.com/iCodePoet/wakedog-models), with their test results
- **Your own words**: import any openWakeWord word model as an `.onnx` file
- **Tuning**: a live score and adjustable sensitivity for each word

> [!NOTE]
> This is an early preview. The automated tests use synthetic speech. Accuracy with real voices through a real microphone, and battery usage, have not been measured yet. The macOS, iOS, Windows and Linux apps are the newest. Only automated tests have run them so far, and they have not been tried with a real microphone.

## Built on openWakeWord

| | From openWakeWord | Made for WakeDog |
| --- | --- | --- |
| **Detection** | The method: sound becomes a spectrogram, then embeddings, then a score for each word | Engines that follow it, written in Kotlin, Swift and C# (Windows and Linux). Tests compare all three with the same reference scores |
| **Models** | The ready-made words, and the design of the two models that every word shares | The files of [those two models](spec/models/README.md), one of them converted from Google's speech_embedding ([paper](https://arxiv.org/abs/2002.01322)) |
| **Your own words** | The idea of training only a small word model, from synthetic speech | A [training tool](training/README.md) with its own code and voices, which also handles Korean |
| **Apps** | | The Android, macOS, iOS, Windows and Linux apps |

WakeDog is an independent project. It is not affiliated with or endorsed by openWakeWord or its author, so please report problems with WakeDog [here](https://github.com/iCodePoet/wakedog/issues) and not to them. To detect wake words in a Python program, use openWakeWord itself.

openWakeWord's code and its models have different licenses, and its ready-made words are for non-commercial use only. See [License](#license).

## Get started

On a phone with Android 8.0 or later:

1. Download the APK from [Releases](https://github.com/iCodePoet/wakedog/releases) and open it on the phone. Android asks you to allow installing apps from this source.
2. In the app, download a wake word.
3. Tap **Start listening** and say the word.

For the other platforms, there is no download yet. Follow the build instructions for [macOS](macos/README.md#build-and-test), [iOS](ios/README.md#run-it-on-your-iphone), [Windows](windows/README.md#build-and-test) or [Linux](linux/README.md#build-and-test), then download a word and start listening in the same way.

## Make your own word

Type a word, and the training tool speaks it in many synthetic voices and trains a model from them. You don't record anything, and you don't need a GPU.

```sh
cd training
python -m venv .venv && . .venv/bin/activate      # Windows: .venv\Scripts\activate
pip install -r requirements.txt
python -m wakedog_train "hey claude" --language en
```

Or [train it in the browser with Google Colab](https://colab.research.google.com/github/iCodePoet/wakedog/blob/main/training/train.ipynb), free and with nothing to install. That takes a little over two hours.

Copy the `.onnx` file from `output/` to your phone or computer and import it in the app. The [training guide](training/README.md) covers Korean words, download size, training time and test results.

## Use words that others made

[**WakeDog models**](https://github.com/iCodePoet/wakedog-models) is a collection of wake words that people trained and shared, such as "헤이 클로드". Its table shows how well each one did in the same test, so you can decide which to try. In the app, choose **Show words that others shared** to see the list and download from it.

Made a word that works for you? [Share it](https://github.com/iCodePoet/wakedog-models/blob/main/CONTRIBUTING.md) with a pull request, which you can send from the browser.

## Use it in your own app

WakeDog's detection is also a library, so your app can do something when somebody says a word. You give it a word model and a few lines of code, and it takes care of the microphone:

```kotlin
val listener = WakeWordListener(context, WakeWord.fromAsset(context, "my_word.onnx")) { detection ->
    // Your code goes here.
}
listener.start()
```

| For | Language | Package | Guide | Example |
| --- | --- | --- | --- | --- |
| **Android** | Kotlin | Gradle: `io.github.icodepoet:wakedog` | [Guide](android/listener/README.md) | [examples/android](examples/android) |
| **iOS and macOS** | Swift | Swift package: this repository | [Guide](apple/README.md#use-it-in-your-app) | [examples/apple](examples/apple) |
| **Windows and Linux** | C# | NuGet: `WakeDog` | [Guide](dotnet/README.md) | [examples/dotnet](examples/dotnet) |
| **Any language** on macOS, Windows and Linux | | The command `wakedog listen`, which prints every detection | [macOS](macos/README.md#in-a-terminal-and-in-scripts), [Windows](windows/README.md#in-a-terminal-and-in-scripts), [Linux](linux/README.md#in-a-terminal) | |

Every library also has a `WakeWordDetector`, which takes audio that your app already has and leaves the microphone to you.

> [!NOTE]
> The packages are not published yet. Until then, the package names above do not work.

The libraries are free for commercial use too, under the Apache License 2.0. They contain no words, and every word model has its own license. Those you train yourself allow commercial use, and [openWakeWord's ready-made ones](#license) do not.

## Questions and answers

**Does it work offline?** Yes. You need the internet once, to download a wake word. After that, detection runs without a connection, an account or an access key.

**Which custom wake words can I make?** Any English or Korean phrase. Two words, or at least three syllables, work better than a short single word.

**Does it start a voice assistant?** Not yet. The app shows a notification when it hears the word. To do something else, [use the library or the command](#use-it-in-your-own-app).

**Can I use the detection in my own app?** Yes, also in a commercial one. See [Use it in your own app](#use-it-in-your-own-app).

**Is it an alternative to Porcupine?** For personal projects on the platforms above, it can be. The website [compares WakeDog with Porcupine, openWakeWord, sherpa-onnx and microWakeWord](https://icodepoet.github.io/wakedog/compare/), and says when another one fits better.

## What's in this repository

| Folder | Contents |
| --- | --- |
| [`android/`](android/) | The Android app and the library for Kotlin, with build and release instructions |
| [`macos/`](macos/) | The Mac app, with build instructions |
| [`ios/`](ios/) | The iPhone app, with build instructions |
| [`apple/`](apple/) | The library for Swift, and the screens that the Mac and iPhone apps share |
| [`windows/`](windows/) | The Windows app, with build instructions |
| [`linux/`](linux/) | The Linux app and command, with build instructions |
| [`dotnet/`](dotnet/) | The library for C#, and what the Windows and Linux apps share |
| [`examples/`](examples/) | A small app for each library |
| [`training/`](training/) | The tool that builds a model from a word you type |
| [`spec/`](spec/) | The model and settings formats, model catalog and reference test scores shared by every platform |
| [`site/`](site/) | The [website](https://icodepoet.github.io/wakedog/) |
| [`assets/mascot/`](assets/mascot/) | The WakeDog mascot and icons |

## Contributing

You don't have to write code. Say a wake word 20 times and [tell us how often it heard you](https://github.com/iCodePoet/wakedog/issues/new?template=device.yml), [ask for a word](https://github.com/iCodePoet/wakedog-models/issues/new?template=request.yml), or [share one you made](https://github.com/iCodePoet/wakedog-models/blob/main/CONTRIBUTING.md). Nobody has measured WakeDog with real voices yet, so your numbers would be among the first.

If you do write code, start with a [good first issue](https://github.com/iCodePoet/wakedog/issues?q=is%3Aissue+is%3Aopen+label%3A%22good+first+issue%22) and [CONTRIBUTING.md](CONTRIBUTING.md).

### Contributors

Thank you to everyone who has written code, shared a wake word or tested with their own voice:

<!-- contributors:start -->
<a href="https://github.com/iCodePoet"><img src="https://avatars.githubusercontent.com/u/29420674?s=128&amp;v=4" width="64" height="64" alt="iCodePoet" title="iCodePoet"></a>
<a href="https://github.com/iCodePoet/wakedog/blob/main/CONTRIBUTING.md"><img src="https://raw.githubusercontent.com/iCodePoet/wakedog/main/assets/contributors/you.svg" width="64" height="64" alt="You?" title="You?"></a>
<!-- contributors:end -->

## License

- **Code and shared models**: this repository, including the [two models that every word needs](spec/models/README.md), is under the [Apache License 2.0](LICENSE), the same license as openWakeWord's code. See [NOTICE](NOTICE) for credits.
- **Ready-made words** ("hey jarvis", "alexa", "hey mycroft" and "hey rhasspy"): these are openWakeWord's models, under **CC BY-NC-SA 4.0 (non-commercial use only)**. They are not included in this repository or in the apps. The apps show their license first, then download them from where openWakeWord publishes them.
- **Shared words**: each model in [WakeDog models](https://github.com/iCodePoet/wakedog-models) has its own license, shown in its table.
- **Your own words**: the training tool marks them as Apache 2.0, which allows commercial use. See [what they are made from](training/README.md#licenses).
