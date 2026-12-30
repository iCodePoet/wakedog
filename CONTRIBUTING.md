# Contributing

Thank you for helping with WakeDog. Please write issues, pull requests, comments and documentation in English.

## Ways to help

| If you have | You can |
| --- | --- |
| 10 minutes and a phone or computer | Say a wake word 20 times and [report how often it was heard](https://github.com/iCodePoet/wakedog/issues/new?template=device.yml), good or bad |
| A word in mind | [Ask for it](https://github.com/iCodePoet/wakedog-models/issues/new?template=request.yml), or [make and share it](https://github.com/iCodePoet/wakedog-models/blob/main/CONTRIBUTING.md) |
| Found a bug | [Report it](https://github.com/iCodePoet/wakedog/issues/new?template=bug.yml). For a missed word or a false alarm, the score shown in the app helps a lot |
| Time to write code or text | Pick a [good first issue](https://github.com/iCodePoet/wakedog/issues?q=is%3Aissue+is%3Aopen+label%3A%22good+first+issue%22), and leave a comment so that nobody else starts on it too |

Your GitHub picture then appears [in the README](README.md#contributors). For a report, that happens only if you tick the box in the form. If you would rather not be shown, say so in an issue.

Don't attach recordings of other people without their permission.

## Making a change

1. For a larger change, open an issue first so we can agree on the approach.
2. Run the tests for the part you changed. See [`android/README.md`](android/README.md), [`apple/README.md`](apple/README.md), [`windows/README.md`](windows/README.md), [`linux/README.md`](linux/README.md) and [`training/README.md`](training/README.md).
3. A change to the detection pipeline or the file formats also has to update [`spec/README.md`](spec/README.md), which every platform follows.
4. App text goes in both English and Korean: `values/strings.xml` and `values-ko/strings.xml` on Android, `en.lproj` and `ko.lproj` in `apple/Resources/` for Mac and iPhone, `Strings.resx` and `Strings.ko.resx` in `dotnet/WakeDog.Presentation/` for Windows and Linux. If you don't speak Korean, say so in the pull request.
5. To translate the apps to another language, translate a copy of the English file for each platform, for example `values-fr/strings.xml`, `fr.lproj` and `Strings.fr.resx` for French. The apps list the languages that they have files for, with two extra steps. On Android, also add the language to `res/xml/locales_config.xml`. On Mac and iPhone, also translate `InfoPlist.strings` in `macos/Resources/` and `ios/WakeDog/`, and add the language to `knownRegions` in `ios/WakeDog.xcodeproj/project.pbxproj`.

## Models and data

To share a wake word, add it to [WakeDog models](https://github.com/iCodePoet/wakedog-models/blob/main/CONTRIBUTING.md) instead of this repository.

Don't add model files or recordings to the repository unless their license clearly allows it. openWakeWord's models are for non-commercial use only and must stay out of the repository and the app packages. The two in [`spec/models/`](spec/models/) are built without them.

By contributing, you agree that your contribution is licensed under the [Apache License 2.0](LICENSE).
