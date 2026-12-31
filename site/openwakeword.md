---
title: "openWakeWord on Android, iPhone, Mac, Windows and Linux, without Python"
description: "WakeDog is an unofficial port of openWakeWord to Android, iOS, macOS, Windows and Linux. How it relates to the original, and how to use your .onnx models."
permalink: /openwakeword/
nav: openWakeWord
nav_order: 8
---
# openWakeWord on Android, iPhone, Mac, Windows and Linux

[openWakeWord](https://github.com/dscripka/openWakeWord) is an open source wake word framework for Python by David Scripka. WakeDog is an unofficial port: it rewrites the detection for each platform and puts an app around it, so you can use openWakeWord models on a phone or computer without Python.
{: .lead}

## What comes from where

<div class="scroll" markdown="1">

| | From openWakeWord | Made for WakeDog |
| --- | --- | --- |
| **Detection** | The method: sound becomes a spectrogram, then embeddings, then a score for each word | Engines that follow it, in Kotlin, Swift and C# (for Windows and Linux) |
| **Models** | The ready-made words, and the design of the two models that every word shares | The files of [those two models]({{ site.repo }}/blob/main/spec/models/README.md), one of them converted from Google's speech_embedding |
| **Your own words** | The idea of training only a small word model from synthetic speech | A [training tool]({{ '/custom-wake-word/' | relative_url }}) with its own code and voices, which also handles Korean |
| **Apps** | | The Android, iPhone, Mac, Windows and Linux apps |

</div>

Automated tests give all three engines the same audio and compare every score with a reference that was computed in Python. Each score has to match within 0.001.

## Use a model you already have

WakeDog imports openWakeWord word models in ONNX format. The model has to be a single `.onnx` file with one input of shape `[1, N, 96]` and one score as output. A `.tflite` file does not work, so export the model as ONNX.

1. Choose **Import an .onnx file** in the app.
2. Say the word and adjust the sensitivity while you watch the live score.

## Which one should I use?

- **Use openWakeWord** to detect wake words in a Python program, for example on a Raspberry Pi. It is the original, and WakeDog has no Python library.
- **Use WakeDog** when you want an app on Android, iOS, macOS, Windows or Linux, a command for scripts that needs no Python, or [a library]({{ '/library/' | relative_url }}) for Kotlin, Swift or C#.

If neither fits, the [comparison]({{ '/compare/' | relative_url }}) lists other engines.

## Licenses

openWakeWord's code is under the Apache License 2.0, like WakeDog's. Its models are under CC BY-NC-SA 4.0, for **non-commercial use only**. WakeDog does not include them. When you choose a ready-made word, the app shows you the license first and then downloads it from where openWakeWord publishes it.

The two models that every word needs are part of WakeDog, under the Apache License 2.0. They were [made without openWakeWord's files]({{ site.repo }}/blob/main/spec/models/README.md).

WakeDog is not affiliated with or endorsed by openWakeWord or its author. Please report problems with WakeDog [to WakeDog]({{ site.repo }}/issues).
