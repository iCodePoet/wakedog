# .NET code

This is two things: the packages that developers install with NuGet, and the code that the [Windows](../windows/) and [Linux](../linux/) apps share.

| Folder | What it is |
| --- | --- |
| `WakeDog/` | The [WakeDog package](WakeDog/README.nuget.md): listens to the microphone and runs your code. It takes the microphone code from the two apps |
| `WakeDog.Core/` | The [WakeDog.Core package](WakeDog.Core/README.nuget.md): the detection engine, for audio that your app already has |
| `WakeDog.Presentation/` | Only for the apps: the [shared formats](../spec/README.md), model storage, what the windows show without the windows themselves, and the texts in English and Korean |
| `WakeDog.Tests/`, `WakeDog.Core.Tests/` | Tests for the packages, and for the engine and the apps' code. They run on Windows and Linux, and `WakeDog.Core.Tests` also on Mac |

In the packages, only the `WakeDog` namespace is public. Everything in `WakeDog.Core` is internal, so it can change without breaking anyone's code.

Run the tests with the [.NET 10 SDK](https://dotnet.microsoft.com/download), after `scripts/fetch-models.sh`:

```sh
cd dotnet
dotnet test WakeDog.Core.Tests
dotnet test WakeDog.Tests
```

On Windows, also run `scripts/fetch-onnxruntime-windows.sh` first.

## The packages

`check-packages.sh` builds both into `dist/`, checks which files are in them, and builds and runs the [example](../examples/dotnet/) with them. It runs on Linux and needs `scripts/fetch-onnxruntime-windows.sh` first. The version is in [`VERSION`](../VERSION).

`WakeDog` includes ONNX Runtime for each system instead of depending on Microsoft's package, because that one has a Windows build which is registered for [Windows' usage data collection](../windows/README.md#onnx-runtime).
