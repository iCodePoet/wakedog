# WakeDog for Windows

Runs on 64-bit Windows 10 (version 22H2) and Windows 11, on Intel and AMD processors.

- `src/WakeDog/`: the window (WPF), the icon in the notification area, the microphone and the notifications
- [`../dotnet/`](../dotnet/): the detection engine, model storage, listening loop and app texts, shared with the Linux app

## Build and test

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Git for Windows](https://gitforwindows.org/). In Git Bash, with Python 3 installed:

```sh
scripts/fetch-models.sh                 # download the models for the tests (non-commercial license, not in this repository)
scripts/fetch-onnxruntime-windows.sh    # download the library that runs the models
cd windows
dotnet test
dotnet publish src/WakeDog -c Release -o dist/WakeDog
dist/WakeDog/WakeDog.exe
```

The `dist/WakeDog` folder is the whole app. It includes .NET, so it runs on a PC where nothing else is installed. Keep the files together.

The app is not signed with a certificate, so Windows SmartScreen may warn about a copy that was downloaded from the internet. **More info**, then **Run anyway** starts it.

## Listening

- WakeDog uses the default input device from the Windows sound settings and follows it when it changes.
- It keeps listening when you close the window or the display turns off. The dog at the right end of the taskbar is awake while it listens, and you can stop it or quit there. Windows may hide the icon behind the **^** arrow.
- It does not keep the computer awake, and it cannot hear anything while the computer is asleep. It continues after the computer wakes up.
- It does not start by itself when you sign in.
- If Windows blocks the microphone, turn on **Settings > Privacy & security > Microphone**, including **Let desktop apps access your microphone**.

The app uses the language of Windows if it is translated to it, and English otherwise. You can choose another one at the bottom of the window.

Models and settings are in `%LOCALAPPDATA%\WakeDog`. To remove WakeDog, quit it and delete that folder and the app's folder.

## In a terminal and in scripts

`WakeDog.exe listen` runs without a window and prints the time, the word and the score of every detection. Everything else goes to the error output, so a script can read the detections. In PowerShell:

```powershell
.\WakeDog.exe listen | ForEach-Object {
    $time, $word, $score = $_ -split ' '
    "$word at $time"
}
```

To only look at the detections, use `.\WakeDog.exe listen | Out-Host`. Without the `|`, PowerShell does not wait for an app that has a window, and its prompt gets in between.

You choose the words in the window, or with [the same commands as on Linux](../linux/README.md#in-a-terminal), such as `.\WakeDog.exe download hey_jarvis`. A change applies the next time it starts to listen.

To react to a word inside your own program instead, use [the library](../dotnet/README.md).

## ONNX Runtime

ONNX Runtime is the library that runs the models. Microsoft's own Windows builds register its events with Windows' usage data collection, and Windows may send them to Microsoft, depending on its privacy settings ([details](https://github.com/microsoft/onnxruntime/blob/main/docs/Privacy.md)). The library's switch for this is not enough, because Windows can turn the events on again while the app runs.

WakeDog therefore uses the build of version 1.28.0 from [conda-forge](https://github.com/conda-forge/onnxruntime-feedstock), a community project that builds the same source without that registration. `scripts/fetch-onnxruntime-windows.sh` downloads it and checks its SHA-256, and a test fails if the library contains the registration or the uploader that newer versions have. Check this again when you upgrade, because from version 1.29 on, the source turns on an uploader by default.

The script also gets the four Visual C++ files that the library needs, so that users don't have to install them.
