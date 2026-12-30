# WakeDog for Linux

Runs on 64-bit Linux, on Intel and AMD processors (x64) and on ARM processors such as the one in a Raspberry Pi 4 or 5 (arm64). One program works in two ways:

- **With a window**: `wakedog` opens the app, with the same features as on the other platforms.
- **Without a window**: `wakedog listen` runs in a terminal or in the background and prints a line for every detection. It is meant for servers, small computers and scripts.

It needs glibc 2.27 or later (Ubuntu 18.04, Debian 10 or newer), OpenSSL for the downloads, and a sound system: PipeWire, PulseAudio or plain ALSA. The window also needs fontconfig and X11, or Wayland with XWayland, which desktops normally include. Alpine Linux does not work, because it has no glibc.

## Build and test

You need the [.NET 10 SDK](https://learn.microsoft.com/dotnet/core/install/linux) and Python 3.

```sh
scripts/fetch-models.sh      # download the models for the tests (non-commercial license, not in this repository)
cd linux
dotnet test
dotnet publish src/WakeDog -c Release -o dist/wakedog                    # for a Raspberry Pi, add: -r linux-arm64
tests/end-to-end.sh dist/wakedog/wakedog                                 # optional, needs PulseAudio
```

The `dist/wakedog` folder is the whole app. It includes .NET. Run `dist/wakedog/wakedog` right there, or install it for your user, with an entry in the applications menu:

```sh
dist/wakedog/install.sh                  # to remove it again: install.sh --uninstall
```

The code is in these places:

- `src/WakeDog/`: the window ([Avalonia](https://avaloniaui.net/)), the icon in the panel, the notifications, the commands and the microphone
- [`../dotnet/`](../dotnet/): the detection engine, model storage, listening loop and app texts, shared with the Windows app

Avalonia's build tools normally report every build to its makers. This project leaves out the package that does it.

## In a terminal

```sh
wakedog download hey_jarvis              # shows the license and asks
wakedog import my_word.onnx              # a word that you trained yourself
wakedog words                            # what is installed
wakedog shared                           # words that others shared, with their test results
wakedog set hey_jarvis 0.4               # the score that counts as heard, or: on, off
wakedog listen --scores                  # live scores, to find a good value
wakedog language en                      # the language of the texts, or: system
```

`wakedog listen` prints the time, the word and the score. Everything else goes to the error output, so a script can read the detections:

```sh
wakedog listen | while read -r time word score; do
  echo "$word at $time"
done
```

The detections look the same in every language.

A change to the words or scores applies the next time `wakedog listen` starts.

To keep it running in the background after `install.sh`, use the systemd service:

```sh
systemctl --user enable --now wakedog
journalctl --user -u wakedog -f          # the detections
loginctl enable-linger                   # also without signing in
```

## Listening

- WakeDog uses the default microphone of the sound settings and follows it when it changes. While it listens, you can also move it to another microphone, for example in `pavucontrol`. On a computer with only ALSA, it uses the device named `default`.
- When you close the window, WakeDog keeps listening and stays in the panel as a dog that is awake while it listens. **GNOME has no place for such icons** unless an extension like [AppIndicator](https://extensions.gnome.org/extension/615/appindicator-support/) adds it. Ubuntu includes one. Without it, closing the window also quits WakeDog, so minimize it instead.
- It does not keep the computer awake, and it cannot hear anything while the computer is asleep.
- The window does not open by itself when you sign in.

Models and settings are in `~/.local/share/wakedog`, for the window and the commands. While the window is open, change them there and not with the commands.

## ONNX Runtime

ONNX Runtime is the library that runs the models. This app uses version 1.28.0 from Microsoft's NuGet package. Its Linux library has no code that connects to the internet. In the newest version that we looked at, 1.32.0, it includes an uploader that sends usage data to Microsoft. A test fails if the library contains the address of that uploader, so check this again when you upgrade.
