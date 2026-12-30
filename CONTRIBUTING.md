# Contributing

Thank you for helping with WakeDog. Please write issues, pull requests, comments and documentation in English.

## Reporting a problem

Include your phone or computer model, Android, macOS, Windows or Linux version, WakeDog version and the wake word you used. For a missed word or a false alarm, the score shown in the app helps a lot. Don't attach recordings of other people without their permission.

## Making a change

1. For a larger change, open an issue first so we can agree on the approach.
2. Run the tests for the part you changed. See [`android/README.md`](android/README.md), [`macos/README.md`](macos/README.md), [`windows/README.md`](windows/README.md), [`linux/README.md`](linux/README.md) and [`training/README.md`](training/README.md).
3. A change to the detection pipeline or the file formats also has to update [`spec/README.md`](spec/README.md), which every platform follows.
4. App text goes in both English and Korean: `values/strings.xml` and `values-ko/strings.xml` on Android, `en.lproj` and `ko.lproj` on the Mac, `Strings.resx` and `Strings.ko.resx` in `dotnet/WakeDog.Presentation/` for Windows and Linux. If you don't speak Korean, say so in the pull request.

## Models and data

To share a wake word, add it to [WakeDog models](https://github.com/iCodePoet/wakedog-models/blob/main/CONTRIBUTING.md) instead of this repository.

Don't add model files or recordings to the repository unless their license clearly allows it. The openWakeWord models are for non-commercial use only and must stay out of the repository and the app packages.

By contributing, you agree that your contribution is licensed under the [Apache License 2.0](LICENSE).
