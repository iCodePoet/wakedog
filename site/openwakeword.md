---
title: "openWakeWord on Android, iPhone, Mac, Windows and Linux, without Python"
description: "WakeDog is an unofficial port of openWakeWord to Android, iOS, macOS, Windows and Linux. How it relates to the original, and how to use your .onnx models."
permalink: /openwakeword/
nav: openWakeWord
nav_order: 7
---
# openWakeWord on Android, iPhone, Mac, Windows and Linux

[openWakeWord](https://github.com/dscripka/openWakeWord) is an open source wake word framework for Python by David Scripka. WakeDog is an unofficial port: it rewrites the detection for each platform and puts an app around it, so you can use openWakeWord models on a phone or computer without Python.
{: .lead}

## What comes from where

<div class="scroll" markdown="1">

| | From openWakeWord | Made for WakeDog |
| --- | --- | --- |
| **Detection** | The method: sound becomes a spectrogram, then embeddings, then a score for each word | Engines that follow it, in Kotlin, Swift and C# (for Windows and Linux) |
| **Models** | The two models that every word shares, and the ready-made words | None of the ready-made ones |
| **Your own words** | The idea of training only a small word model from synthetic speech | A [training tool]({{ '/custom-wake-word/' | relative_url }}) with its own code and voices, which also handles Korean |
| **Apps** | | The Android, iPhone, Mac, Windows and Linux apps |

</div>

Automated tests give all three engines the same audio and compare every score with a reference that was computed in Python. Each score has to match within 0.001.

## Use a model you already have

WakeDog imports openWakeWord word models in ONNX format. The model has to be a single `.onnx` file with one input of shape `[1, N, 96]` and one score as output. A `.tflite` file does not work, so export the model as ONNX.

1. Download any ready-made word in the app. That also gets the two shared models.
2. Choose **Import an .onnx file**.
3. Say the word and adjust the sensitivity while you watch the live score.

## Which one should I use?

- **Use openWakeWord** to detect wake words in a Python program, for example on a Raspberry Pi. It is the original, and WakeDog has no Python library.
- **Use WakeDog** when you want an app on Android, iOS, macOS, Windows or Linux, a Linux command that needs no Python, or Kotlin, Swift or C# source code that follows the same method.

If neither fits, the [comparison]({{ '/compare/' | relative_url }}) lists other engines.

## Licenses

openWakeWord's code is under the Apache License 2.0, like WakeDog's. Its models are under CC BY-NC-SA 4.0, for **non-commercial use only**. WakeDog does not include them. The app shows you the license first and then downloads them from where openWakeWord publishes them.

WakeDog is not affiliated with or endorsed by openWakeWord or its author. Please report problems with WakeDog [to WakeDog]({{ site.repo }}/issues).
