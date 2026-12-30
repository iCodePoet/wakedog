# WakeDog for iPhone

Runs on iPhones with iOS 17 or later. This folder has the Xcode project and what only the iPhone needs. The detection engine and the main screen are in [`apple/`](../apple/), which the Mac app uses too.

> [!NOTE]
> This version has only been tested in the simulator. Hearing a real voice, listening with the screen locked, phone calls, headphones and battery use have not been checked on an iPhone yet.

## Run it on your iPhone

You need a Mac with Xcode 16 or later that supports the iOS version on your iPhone, and an Apple Account. A free account works.

1. Download the library that runs the models:

   ```sh
   scripts/fetch-onnxruntime-apple.sh ios
   ```

2. Create `ios/Local.xcconfig` with your team and an app id of your own. Git ignores this file, so your team does not end up in a commit. With a free account, choose the team once under **Signing & Capabilities**, then copy the ID from the project file and undo that change.

   ```
   DEVELOPMENT_TEAM = ABCDE12345
   WAKEDOG_BUNDLE_ID = com.example.wakedog
   ```

3. Open `ios/WakeDog.xcodeproj` in Xcode, and add your Apple Account under **Settings** > **Accounts**.
4. Connect the iPhone, select it at the top of the window and press **Run**. The first time, iOS asks you to turn on Developer Mode and to trust the developer.

An app installed with a free account [stops opening after 7 days](https://developer.apple.com/help/account/basics/about-your-developer-account). Run it from Xcode again to renew it.

There is no download, because iOS only installs apps that are signed for the device or come from the App Store or TestFlight.

## Listening in the background

iOS lets an app keep recording in the background when it has the `audio` background mode and started recording [while it was on screen](https://developer.apple.com/forums/thread/826462). WakeDog follows these rules, which means:

- **It keeps listening** when the screen turns off or you use another app. iOS shows an [orange dot](https://support.apple.com/108331) while the microphone is on.
- **A phone call pauses it**, and so can Siri or another app that records. WakeDog tries to continue afterwards. If iOS does not allow that in the background, open the app again. A notification tells you when it is paused.
- **It stops** when you swipe the app away in the app switcher or restart the iPhone. iOS has no way for an app to start listening by itself.

App Review Guideline [2.5.4](https://developer.apple.com/app-store/review/guidelines/#software-requirements) only allows background modes for their intended purpose and does not list recording among its examples. Whether the App Store would accept an app that always listens is therefore uncertain.

## Test

```sh
scripts/fetch-onnxruntime-apple.sh ios
cd ios
xcodebuild test -scheme WakeDog -destination 'platform=iOS Simulator,name=iPhone 17'
```

This downloads "hey jarvis" in the simulator and starts listening. The engine has its own tests in [`apple/`](../apple/README.md#test).
