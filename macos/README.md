# WakeDog for Mac

Runs on Macs with Apple silicon and macOS 14 or later.

This folder has the window, the menu bar item and the build script. The detection engine and the main screen are in [`apple/`](../apple/), which the iPhone app uses too.

## Build and test

You need Xcode 16 or later.

```sh
scripts/fetch-onnxruntime-apple.sh macos   # download the library that runs the models
cd macos
scripts/build-app.sh                       # creates dist/WakeDog.app
open dist/WakeDog.app
```

The tests are in the shared package. See [`apple/README.md`](../apple/README.md#test).

`build-app.sh` signs the app ad hoc, which means without a developer certificate. macOS ties the microphone permission to the signature, so it asks again after every ad hoc rebuild. To avoid that, set `SIGN_IDENTITY` to the name of your own certificate. Such builds are for the Mac that built them. Sharing the app needs a Developer ID certificate and notarization by Apple, which are not set up yet.

## In a terminal and in scripts

`WakeDog listen` runs without a window and prints the time, the word and the score of every detection. Everything else goes to the error output, so a script can read the detections:

```sh
/Applications/WakeDog.app/Contents/MacOS/WakeDog listen | while read -r time word score; do
  echo "$word at $time"
done
```

With `--scores` it also shows the live scores, to find a good value. You choose the words and their scores in the window. A change applies the next time it starts to listen. macOS asks for the microphone permission for your terminal app, not for WakeDog.

To react to a word inside your own program instead, use [the library](../apple/README.md#use-it-in-your-app).

## Listening

- WakeDog uses the default microphone from System Settings and follows it when it changes.
- It keeps listening when you close the window or the display turns off. The dog in the menu bar lifts an ear while it listens, and you can stop it there.
- It does not keep the Mac awake, and it cannot hear anything while the Mac is asleep. It continues after the Mac wakes up.
- It does not start by itself when you log in.

Models and settings are in `~/Library/Application Support/WakeDog`.
