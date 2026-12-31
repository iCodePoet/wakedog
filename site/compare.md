---
title: "Wake word engines compared: openWakeWord, Porcupine and others"
description: "Open source wake word options and Porcupine side by side: platforms, custom words and licenses for WakeDog, openWakeWord, sherpa-onnx and microWakeWord."
permalink: /compare/
nav: Compare
nav_order: 9
---
# Wake word engines compared

WakeDog is one of several ways to detect a wake word on the device, and the best one depends on your project. This page compares what each project says about itself, checked in December 2026. We have not measured their accuracy against each other.
{: .lead}

<div class="scroll" markdown="1">

| | What it is | Runs on | Custom words | License |
| --- | --- | --- | --- | --- |
| **WakeDog** | Apps, and libraries for Kotlin, Swift and C# (packages not published yet) | Android, iOS, macOS, Windows, Linux | Train from a typed word, English and Korean | Code and your own words Apache 2.0, ready-made words non-commercial |
| [**openWakeWord**](https://github.com/dscripka/openWakeWord) | Python library | Linux and Windows | Train in a notebook, English | Code Apache 2.0, included models non-commercial |
| [**openwakeword-android-kt**](https://github.com/Re-MENTIA/openwakeword-android-kt) | Kotlin library that runs openWakeWord models | Android 6.0 or later | Import ONNX models | Code Apache 2.0 |
| [**sherpa-onnx**](https://k2-fsa.github.io/sherpa/onnx/kws/index.html) | Speech toolkit with keyword spotting | Android, iOS, Windows, macOS, Linux and more | Write the word in a text file, no training. Models for English and Chinese | Code Apache 2.0 |
| [**microWakeWord**](https://github.com/OHF-Voice/micro-wake-word) | Models for microcontrollers | Low-power chips, through TensorFlow Lite for Microcontrollers | Train in a notebook, for advanced users | Code Apache 2.0 |
| [**Porcupine**](https://github.com/Picovoice/porcupine) | Commercial engine with SDKs | Android, iOS, Windows, macOS, Linux, browsers, microcontrollers | Made in Picovoice's web console, nine languages | SDK code Apache 2.0, needs an access key |

</div>

For the projects other than WakeDog and openWakeWord, check the license of each model you use as well.

## Looking for a Porcupine alternative?

Porcupine needs an access key from Picovoice. Its [FAQ](https://picovoice.ai/docs/faq/general) says there are currently "no dedicated free or paid plans for personal or non-commercial use", and offers a free trial for enterprise developers.

- **For a personal project on a phone or computer**, WakeDog needs no key or account. It is a young project and has fewer platforms than Porcupine.
- **For a personal project in Python**, use openWakeWord.
- **For a commercial product**, openWakeWord's own models don't fit, because they are for non-commercial use only. That includes WakeDog's ready-made words, such as "hey jarvis". A word that you train with WakeDog is marked Apache 2.0, but WakeDog has not been measured with real voices yet. Also look at Porcupine, or at sherpa-onnx and the license of its models.

## Which one fits?

- **An app you can install and try on Android**: [WakeDog]({{ '/android/' | relative_url }})
- **A library for your own Android app**: sherpa-onnx, openwakeword-android-kt, or [WakeDog's library]({{ '/library/' | relative_url }}) once its package is published
- **A Raspberry Pi or a Linux server**: openWakeWord for Python programs, or the [`wakedog listen` command]({{ '/linux/' | relative_url }}), which has not been tried on a real Raspberry Pi yet
- **An ESP32-S3 or a similar microcontroller**: microWakeWord
- **A new word without any training**: sherpa-onnx
- **A Korean wake word**: [WakeDog's training tool]({{ '/custom-wake-word/' | relative_url }}) or Porcupine

Is something here out of date? Please [open an issue]({{ site.repo }}/issues).
