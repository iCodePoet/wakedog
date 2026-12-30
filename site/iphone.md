---
title: "Wake word detection on iPhone, offline and open source"
description: "WakeDog detects a wake word on iPhones with iOS 17 or later, without the cloud. How to build it with Xcode, and what iOS allows when the screen is off."
permalink: /iphone/
nav: iPhone
nav_order: 2
---
# Wake word detection on iPhone

WakeDog listens for a wake word on the iPhone itself, without the cloud. It needs iOS 17 or later. The app is not in the App Store, so you build it with Xcode on a Mac.
{: .lead}

This is an early version. It has passed automated tests in the simulator, and it starts on a real iPhone. Hearing a real voice, listening with the screen off and battery use have not been checked yet.
{: .note}

## Build it

You need a Mac with Xcode 16 or later that supports the iOS version on your iPhone, and an Apple Account. A free account works, but an app installed with one stops opening after 7 days. Run it from Xcode again to renew it.

1. In Terminal, get the source code and the library that runs the models:

   ```sh
   git clone https://github.com/iCodePoet/wakedog.git
   cd wakedog
   scripts/fetch-onnxruntime-apple.sh ios
   ```

2. Create the file `ios/Local.xcconfig` with your team and an app id of your own, as the [full instructions]({{ site.repo }}/blob/main/ios/README.md#run-it-on-your-iphone) describe.
3. Open `ios/WakeDog.xcodeproj` in Xcode, and add your Apple Account under **Settings** > **Accounts**.
4. Connect the iPhone, select it at the top of the window and press **Run**. The first time, iOS asks you to turn on Developer Mode and to trust the developer.

## Use it

1. Next to a wake word such as "hey jarvis", choose **Download** and accept its license.
2. Choose **Start listening**, allow the microphone, and say the word.

You can also import an openWakeWord word model as an `.onnx` file, including [one that you train yourself]({{ '/custom-wake-word/' | relative_url }}).

## What iOS allows

An iPhone app can keep using the microphone in the background if it started while it was on screen. For WakeDog, this means:

- **It is made to keep listening** when the screen turns off or you use another app. iOS shows an orange dot while the microphone is on.
- **A phone call pauses it**, and so can Siri or another app that records. WakeDog tries to continue afterwards. If iOS does not allow that, open the app again. A notification tells you when it is paused.
- **It stops** when you swipe the app away in the app switcher or restart the iPhone. An iPhone app can't start listening by itself.

The app is in [`ios/`]({{ site.repo }}/tree/main/ios), and the detection engine in Swift, shared with the Mac app, is in [`apple/`]({{ site.repo }}/tree/main/apple).
