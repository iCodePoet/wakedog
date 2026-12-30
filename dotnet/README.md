# Shared .NET code

The [Windows](../windows/) and [Linux](../linux/) apps are built from this code. It has no code for one operating system.

- `WakeDog.Core/`: the detection engine, the [shared formats](../spec/README.md), model storage and the listening loop
- `WakeDog.Presentation/`: what the windows show, without the windows themselves, and the app texts in English and Korean
- `WakeDog.Core.Tests/`: tests for both, which run on Windows, Linux and Mac

Run the tests with the [.NET 10 SDK](https://dotnet.microsoft.com/download), after `scripts/fetch-models.sh`:

```sh
cd dotnet
dotnet test WakeDog.Core.Tests
```

On Windows, also run `scripts/fetch-onnxruntime-windows.sh` first.
