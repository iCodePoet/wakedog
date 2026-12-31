---
title: "Wake word detection on Android, offline and open source"
description: "Install WakeDog on Android 8.0 or later to detect a wake word on the phone, even with the screen off. Setup steps, Android's limits and troubleshooting."
permalink: /android/
nav: Android
nav_order: 1
---
# Wake word detection on Android

WakeDog listens for a wake word on the phone itself, and keeps listening with the screen off. It needs Android 8.0 or later. It is a preview, so you install it from an APK file and not from Google Play.
{: .lead}

## Install it

1. On the phone, download the `.apk` file from [Releases]({{ site.repo }}/releases) and open it. Android asks you to allow installing apps from this source.
2. In the app, choose a wake word such as "hey jarvis", read its license and download it. This is the only step that needs the internet.
3. Tap **Start listening**, allow the microphone, and say the word.

When it hears the word, the phone vibrates and shows a notification, and the app shows the score.

<div class="shots">
  <img src="{{ '/images/app-detected.png' | relative_url }}" width="280" height="515" alt="WakeDog on Android showing that it detected hey jarvis, with the score and the sensitivity slider">
</div>

## Adjust the sensitivity

Every word has a live score from 0 to 1 and a slider. If WakeDog misses you, move the slider to the right. If it reacts when nobody said the word, move it to the left. Watching the score while you say the word shows how much room there is.

## Use your own wake word

Copy an openWakeWord word model (an `.onnx` file) to the phone and tap **Import an .onnx file**. You can [train one from a word that you type]({{ '/custom-wake-word/' | relative_url }}), or [take one that someone shared]({{ '/custom-wake-word/' | relative_url }}#use-a-word-that-someone-shared).

In version 0.1.1, download any ready-made word first. That also gets the two shared models that every word needs. In that version they are openWakeWord's own files, which are for non-commercial use only.

## What Android allows

WakeDog listens in a microphone foreground service, which is a service with a permanent notification. Android sets these limits:

- **You have to start it yourself.** An app may only start using the microphone while it is visible.
- **It stops after a reboot.** Open the app and start listening again.
- **Other apps can take the microphone.** During that time WakeDog may receive silence. The app tells you when this happens, on Android 10 and later.
- **Some phones stop background apps.** If listening ends after a while, exclude WakeDog from battery optimization. The app has a button that opens those settings.

WakeDog keeps the processor awake while it listens, so it uses battery. How much has not been measured yet.

## Build it from source

The source code is in [`android/`]({{ site.repo }}/tree/main/android), with build instructions. It is newer than version 0.1.1: it can also show the words that others shared and lets you choose the language.

To use a wake word in an Android app of your own, see [the library]({{ '/library/' | relative_url }}).
