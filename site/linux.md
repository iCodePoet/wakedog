---
title: "Wake word detection on Linux and Raspberry Pi, without Python"
description: "WakeDog detects a wake word offline on Linux, with a window or as a command for scripts and servers. For x64 and ARM, with PipeWire, PulseAudio or ALSA."
permalink: /linux/
nav: Linux
nav_order: 5
---
# Wake word detection on Linux

WakeDog for Linux listens for a wake word without the cloud and without Python. Use it as an app with a window, or as the command `wakedog listen` on servers, small computers and in scripts.
{: .lead}

There is no download yet, so you build it yourself. It has been tested with synthetic speech and a virtual microphone, but not with a real microphone or on a real Raspberry Pi yet.
{: .note}

## What you need

- A 64-bit computer with an Intel or AMD processor (x64), or an ARM processor (arm64) such as the one in a Raspberry Pi 4 or 5
- A distribution with glibc 2.27 or later, such as Ubuntu 18.04, Debian 10 or newer. Alpine Linux does not work.
- PipeWire, PulseAudio or plain ALSA for the sound

## Build it

You need the [.NET 10 SDK](https://learn.microsoft.com/dotnet/core/install/linux).

```sh
git clone https://github.com/iCodePoet/wakedog.git
cd wakedog/linux
dotnet publish src/WakeDog -c Release -o dist/wakedog
dist/wakedog/install.sh
```

To build for a Raspberry Pi on another computer, add `-r linux-arm64` to the third line. The last line installs WakeDog for your user, with an entry in the applications menu. `install.sh --uninstall` removes it again.

## Listen in a terminal

```sh
wakedog download hey_jarvis     # shows the license and asks
wakedog listen --scores         # live scores, to find a good value
wakedog set hey_jarvis 0.4      # the score that counts as heard
```

To use [a word that you trained yourself]({{ '/custom-wake-word/' | relative_url }}), run `wakedog import my_word.onnx`.

## React to a wake word in a script

`wakedog listen` prints the time, the word and the score for every detection:

```sh
wakedog listen | while read -r time word score; do
  echo "$word at $time"
done
```

There is also a systemd service that keeps it running in the background. The [full instructions]({{ site.repo }}/blob/main/linux/README.md#in-a-terminal) show how to turn it on. For a program of your own, there is also [a C# library]({{ '/library/' | relative_url }}).

## Good to know

- With the window closed, WakeDog keeps listening and stays in the panel as a dog. GNOME only shows such icons with an extension like AppIndicator, which Ubuntu includes. Without it, closing the window also quits WakeDog.
- It cannot hear anything while the computer sleeps.
- The window does not open by itself when you sign in.

The source code is in [`linux/`]({{ site.repo }}/tree/main/linux).
