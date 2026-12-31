---
title: "Wake word detection on Mac, offline and open source"
description: "WakeDog detects a wake word on Macs with Apple silicon, without the cloud or Python. How to build the app, use it from the menu bar and what to expect."
permalink: /mac/
nav: Mac
nav_order: 3
---
# Wake word detection on Mac

WakeDog for Mac listens for a wake word from the menu bar, without the cloud and without Python. It runs on Macs with Apple silicon and macOS 14 or later.
{: .lead}

There is no download yet, so you build the app yourself. It has passed automated tests with synthetic speech, but nobody has tried it with a real microphone yet.
{: .note}

## Build it

You need Xcode 16 or later. In Terminal:

```sh
git clone https://github.com/iCodePoet/wakedog.git
cd wakedog
scripts/fetch-onnxruntime-apple.sh macos    # the library that runs the models
cd macos
scripts/build-app.sh
open dist/WakeDog.app
```

The build has no developer certificate, so it is meant for the Mac that built it. macOS asks for the microphone again after every rebuild. The [full instructions]({{ site.repo }}/blob/main/macos/README.md) explain how to sign it with your own certificate.

## Use it

1. Next to a wake word such as "hey jarvis", choose **Download** and accept its license.
2. Choose **Start listening**, allow the microphone, and say the word.
3. Close the window if you like. WakeDog keeps listening, and the dog in the menu bar lets you stop it. It lifts an ear while it listens.

You can also import an openWakeWord word model as an `.onnx` file, including [one that you train yourself]({{ '/custom-wake-word/' | relative_url }}).

## React to a wake word in a script

`WakeDog listen` runs without a window and prints the time, the word and the score of every detection:

```sh
dist/WakeDog.app/Contents/MacOS/WakeDog listen | while read -r time word score; do
  echo "$word at $time"
done
```

You choose the words in the window first. macOS asks for the microphone permission for your terminal app, not for WakeDog. For a program of your own, there is also [a Swift library]({{ '/library/' | relative_url }}).

## Good to know

- WakeDog follows the default microphone in System Settings.
- It keeps listening while the display is off, but not while the Mac sleeps. It continues after the Mac wakes up.
- It does not start by itself when you log in.

The source code is in [`macos/`]({{ site.repo }}/tree/main/macos), and the detection engine in Swift, shared with the iPhone app, is in [`apple/`]({{ site.repo }}/tree/main/apple).
