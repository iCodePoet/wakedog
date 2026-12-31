---
title: "Wake word detection on Windows, offline and open source"
description: "WakeDog detects a wake word on Windows 10 and 11 without the cloud or Python. How to build the app, use it from the notification area and fix the microphone."
permalink: /windows/
nav: Windows
nav_order: 4
---
# Wake word detection on Windows

WakeDog for Windows listens for a wake word from the notification area, without the cloud and without Python. It runs on 64-bit Windows 10 (version 22H2) and Windows 11, on Intel and AMD processors.
{: .lead}

There is no download yet, so you build the app yourself. It passes its tests on Windows with synthetic speech, but has not been tested with a real voice and microphone.
{: .note}

## Build it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), [Git for Windows](https://gitforwindows.org/) and Python 3. In Git Bash:

```sh
git clone https://github.com/iCodePoet/wakedog.git
cd wakedog
scripts/fetch-onnxruntime-windows.sh    # the library that runs the models
cd windows
dotnet publish src/WakeDog -c Release -o dist/WakeDog
dist/WakeDog/WakeDog.exe
```

The `dist/WakeDog` folder is the whole app and includes .NET, so you can copy it to another PC. Python is only needed for the build. The app is not signed, so Windows SmartScreen may warn about it on a PC that downloaded it.

## Use it

1. Next to a wake word such as "hey jarvis", choose **Download** and accept its license.
2. Choose **Start listening** and say the word.
3. Close the window if you like. WakeDog keeps listening, and the dog icon at the right end of the taskbar lets you stop it or quit.

<div class="shots">
  <img src="{{ '/images/windows-detected.png' | relative_url }}" width="420" height="567" alt="WakeDog on Windows showing that it heard hey jarvis, with the score and more wake words to download">
</div>

You can also import an openWakeWord word model as an `.onnx` file, including [one that you train yourself]({{ '/custom-wake-word/' | relative_url }}).

## React to a wake word in a script

`WakeDog.exe listen` runs without a window and prints the time, the word and the score of every detection. In PowerShell, in the folder of the app:

```powershell
.\WakeDog.exe listen | ForEach-Object {
    $time, $word, $score = $_ -split ' '
    "$word at $time"
}
```

You choose the words in the window first. For a program of your own, there is also [a C# library]({{ '/library/' | relative_url }}).

## Good to know

- WakeDog follows the default input device in the Windows sound settings.
- It keeps listening while the display is off, but not while the PC sleeps. It continues after the PC wakes up.
- It does not start by itself when you sign in.
- If it hears nothing, turn on **Settings > Privacy & security > Microphone**, including **Let desktop apps access your microphone**.

The source code and the full instructions are in [`windows/`]({{ site.repo }}/tree/main/windows).
