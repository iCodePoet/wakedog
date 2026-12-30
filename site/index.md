---
title: "Offline wake word detection for Android, iPhone, Mac, Windows and Linux"
description: "WakeDog is a free, open source app that listens for your wake word on the device, without the cloud or an account. Use a ready-made word or train your own."
---
<img class="banner" src="{{ '/images/banner.svg' | relative_url }}" width="1280" height="400" alt="WakeDog. Say the word. It perks up.">

# Offline wake word detection for Android, iPhone, Mac, Windows and Linux

WakeDog is a free, open source app that waits for a word, the way "Hey Siri" or "Alexa" does, except that you choose the word. The listening happens on your phone or computer. Audio never leaves the device, and there is no account or access key.
{: .lead}

<div class="actions">
  <a href="{{ '/android/' | relative_url }}">Get it for Android</a>
  <a href="{{ '/iphone/' | relative_url }}">Build it for iPhone</a>
  <a href="{{ '/mac/' | relative_url }}">Build it for Mac</a>
  <a href="{{ '/windows/' | relative_url }}">Build it for Windows</a>
  <a href="{{ '/linux/' | relative_url }}">Build it for Linux</a>
</div>

It is an unofficial port of [openWakeWord](https://github.com/dscripka/openWakeWord), a Python framework by David Scripka. WakeDog brings its detection to [phones and computers without Python]({{ '/openwakeword/' | relative_url }}).

<div class="shots">
  <img src="{{ '/images/app-ready.png' | relative_url }}" width="280" height="515" alt="WakeDog on Android before listening, with a Start listening button and the hey jarvis wake word">
  <img src="{{ '/images/app-detected.png' | relative_url }}" width="280" height="515" alt="WakeDog on Android after it detected hey jarvis, showing the score">
</div>

## What it does

- **Ready-made wake words**: "hey jarvis", "alexa", "hey mycroft" and "hey rhasspy".
- **Shared wake words**: pick one from [a collection that anyone can add to](https://github.com/iCodePoet/wakedog-models), with test results for each word.
- **Custom wake words**: [type a word and train a model for it]({{ '/custom-wake-word/' | relative_url }}), in English or Korean, without recording anything. You can also import openWakeWord word models as `.onnx` files.
- **Listening in the background**: with the screen off on a phone, and with the window closed on a computer.
- **Tuning**: a live score and adjustable sensitivity for each word.

When WakeDog hears a word, it shows a notification. It does not start another app or a voice assistant yet. On Linux, the `wakedog listen` command prints every detection, so [a script can react to it]({{ '/linux/' | relative_url }}#react-to-a-wake-word-in-a-script).

This is an early preview. The automated tests use synthetic speech. Accuracy with real voices through a real microphone, and battery usage, have not been measured yet. The iPhone, Mac, Windows and Linux apps are the newest and have not been tried with a real microphone.
{: .note}

## Platforms

<div class="scroll" markdown="1">

| Platform | Status | You need |
| --- | --- | --- |
| [Android]({{ '/android/' | relative_url }}) | Preview, with an APK to download | Android 8.0 or later |
| [iPhone]({{ '/iphone/' | relative_url }}) | Early version that you build yourself | iOS 17 or later, and a Mac with Xcode |
| [Mac]({{ '/mac/' | relative_url }}) | Early version that you build yourself | Apple silicon, macOS 14 or later |
| [Windows]({{ '/windows/' | relative_url }}) | Early version that you build yourself | 64-bit Windows 10 (22H2) or 11, Intel or AMD |
| [Linux]({{ '/linux/' | relative_url }}) | Early version that you build yourself | 64-bit PC, or an ARM computer such as a Raspberry Pi 4 or 5 |

</div>

## Questions and answers

### Does WakeDog work offline?

Yes. The internet is only used to download wake word models. After that, detection runs without a connection.

### Does it send my voice anywhere?

No. Audio is processed on the device and never uploaded. WakeDog also turns off or leaves out the usage reporting of ONNX Runtime, the library that runs the models.

### Is it free?

The app and its code are free under the Apache License 2.0. So are the words that you train with it. The ready-made words, such as "hey jarvis", are openWakeWord's models, licensed for **non-commercial use only** (CC BY-NC-SA 4.0). Words that others shared show their own license before you download them.

### Can I use any word?

You can train a model for any English or Korean phrase. Two words, or at least three syllables, work better than a short single word. See [how to make a custom wake word]({{ '/custom-wake-word/' | relative_url }}).

### Can I use it in my own app?

The detection engines are separate from the apps: plain Kotlin in [`android/engine`]({{ site.repo }}/tree/main/android/engine), Swift in [`apple/Sources/WakeDogCore`]({{ site.repo }}/tree/main/apple/Sources/WakeDogCore) and C# in [`dotnet/WakeDog.Core`]({{ site.repo }}/tree/main/dotnet/WakeDog.Core). They are not published as packages, so you would copy the source. If you want a different kind of engine, see the [comparison]({{ '/compare/' | relative_url }}).
