# Releasing

The apps and the libraries share one version, which is in [`VERSION`](../VERSION). Until 1.0, a new minor version may change the libraries in ways that need changes in the apps that use them.

Neither Maven Central nor NuGet lets anyone change or delete a version afterwards. A mistake needs a new version.

## Every time

1. Raise the version in `VERSION`, in `appVersion` in `android/app/build.gradle.kts` together with `versionCode`, and in the guides and examples:

   ```sh
   git grep -nF 0.2.0 -- '*.md' examples
   ```

2. Describe the changes in `docs/releases/v<version>.md`.
3. If ONNX Runtime for Mac and iPhone changed, update the addresses and SHA-256 in [`Package.swift`](../Package.swift) with what `scripts/pack-onnxruntime-apple.sh` prints, and start the workflow [ONNX Runtime for the Swift package](https://github.com/iCodePoet/wakedog/actions/workflows/onnxruntime-apple.yml).
4. When the commit is on `main` and the tests passed, the Android workflow waits for your approval, and then signs the app and creates the tag and the GitHub release. From then on, Xcode finds the new version of the Swift package.
5. Start [Publish the libraries](https://github.com/iCodePoet/wakedog/actions/workflows/publish-libraries.yml) on the new tag. Do it once without **Publish for real**, which builds and checks everything, and then with it.
6. Approve the run on GitHub. NuGet then has the packages after a few minutes. Maven Central checks them and waits: press **Publish** under [Deployments](https://central.sonatype.com/publishing/deployments).

## Once

- **Maven Central**: the namespace `io.github.icodepoet` belongs to the owner of this repository at [central.sonatype.com](https://central.sonatype.com). The GitHub environment `publish` needs the secrets `MAVEN_CENTRAL_USERNAME` and `MAVEN_CENTRAL_PASSWORD` from a [user token](https://central.sonatype.org/publish/generate-portal-token/), and `SIGNING_KEY` and `SIGNING_KEY_PASSWORD` for a [signing key](https://central.sonatype.org/publish/requirements/gpg/) whose public half is on a key server. The environment accepts only tags that start with `v`, and asks the owner to approve each run.
- **NuGet**: a [trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) policy for this repository, the workflow `publish-libraries.yml` and the environment `publish`. It needs no secret.

## What the packages may contain

Checks fail when a package has something else than expected:

- the license and notice of WakeDog, and those of ONNX Runtime where it is included
- the two [shared models](../spec/models/README.md), which are under the Apache License 2.0
- no word models, because they have other licenses
- no names, email addresses, folders of the computer that built it, or keys ([`scripts/check-private.sh`](../scripts/check-private.sh))
- no build of ONNX Runtime that sends usage data
