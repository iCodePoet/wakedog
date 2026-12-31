# WakeDog for Android

Runs on Android 8.0 (API 26) and later.

**Do you want a wake word in your own app?** Use [the library](listener/README.md).

- `engine/`: the detection engine, and the library `wakedog-core`. It is plain Kotlin with no Android dependency, so you can test it directly on a computer.
- `listener/`: adds the microphone, and is the library `wakedog`.
- `spec/`: reads the catalog and the settings that all WakeDog apps have in common.
- `app/`: the screen, model downloads and imports, and the microphone service.

## Build and test

```sh
scripts/fetch-models.sh                  # download the models for the tests (non-commercial license, not in this repository)
cd android
./gradlew :engine:test :spec:test        # engine and catalog tests
./gradlew :app:assemblePreview           # APK: app/build/outputs/apk/preview/
./gradlew :app:connectedPreviewAndroidTest -Pwakedog.abis=x86_64   # emulator tests
./gradlew :listener:connectedDebugAndroidTest                      # the same for the library
./check-packages.sh                      # packs the libraries and builds examples/android with them
```

The `preview` build is for tests. It is signed with a test key that is public in this repository (`app/preview.keystore`), so that a new APK installs straight over the previous one. Anyone can sign with the same key, so do not install a preview that somebody sends you. Its app ID ends in `.preview`, so it can be on a phone next to the released app.

Releases are signed with a key that only the owner of this repository has. To check that an APK is a real release, compare the SHA-256 of its certificate with [`app/release-certificate.txt`](app/release-certificate.txt):

```sh
apksigner verify --print-certs wakedog-<version>.apk
```

Version 0.1.1 was still a preview build, so later versions do not install over it. Remove it after you install a newer one, or both will listen.

## Releases

1. Raise `appVersion` and `versionCode` in `app/build.gradle.kts`.
2. Describe the changes in `docs/releases/v<version>.md`.
3. Merge to main. If that version has no release yet, the workflow runs the tests and then waits for the owner to approve it on GitHub. After that it signs the APK and creates the tag and the GitHub release.

The key and its password are in the GitHub environment `app-release`, as `APP_SIGNING_KEYSTORE` (a PKCS12 file with the key `wakedog`, as base64) and `APP_SIGNING_PASSWORD`. If the key is lost, nobody can install updates over their app anymore.

## Listening with the screen off

The app listens in a microphone foreground service, which is a service that runs with a permanent notification. Android limits it as follows.

- A service that uses the microphone **has to start while the app is visible**. From Android 14, starting it in the background is an error. ([Documentation](https://developer.android.com/develop/background-work/services/fgs/restrictions-bg-start))
- **It cannot start by itself after a reboot.** Apps that target Android 14 or later may not start a microphone service from the boot broadcast. ([Documentation](https://developer.android.com/about/versions/15/changes/foreground-service-types))
- For the same reason, the app does not restart itself if the system stops the service. Open the app and start listening again.
- While another app uses the microphone, WakeDog may receive silence instead of sound. The screen says so when this happens (Android 10 and later).

The app keeps the CPU awake while it listens, which uses battery. The actual usage has not been measured yet.

## Language

The app uses the language of the phone if it is translated to it, and English otherwise. You can choose another one at the bottom of the screen. Android 13 and later keep this choice, so it is the same one as in the system settings. On older versions, `AppLanguage.kt` keeps and applies it.

## Turning off ONNX Runtime usage data

The official Android build of ONNX Runtime, the library that runs the models, sends usage data to Microsoft by default ([details](https://github.com/microsoft/onnxruntime/blob/main/docs/Privacy.md)). WakeDog prevents this in two ways.

- `WakeDogApp` sets `ORT_DISABLE_TELEMETRY=1` before the library loads.
- `AndroidManifest.xml` removes the components that send the data and the network state permission.

Check that both still work when you upgrade ONNX Runtime. The emulator tests cover both settings.
