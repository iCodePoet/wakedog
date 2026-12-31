---
title: "Add a wake word to your own app with Kotlin, Swift or C#"
description: "WakeDog's detection as an open source library for Android, iOS, macOS, Windows and Linux. It runs your code when somebody says a word, on the device."
permalink: /library/
nav: Library
nav_order: 7
---
# Add a wake word to your own app

WakeDog's detection is also a library. You give it a word model and a few lines of code, and it runs your code when somebody says the word. It takes care of the microphone, works offline, and needs no account or access key.
{: .lead}

The packages are not published yet, so you can't install them by name. Until then, the guides and examples below show how they will work, and you can build them from the source code.
{: .note}

## What there is

<div class="scroll" markdown="1">

| For | Language | You need | Guide | Example |
| --- | --- | --- | --- | --- |
| Android | Kotlin | Android 8.0 or later | [Guide]({{ site.repo }}/blob/main/android/listener/README.md) | [App]({{ site.repo }}/tree/main/examples/android) |
| iOS and macOS | Swift | iOS 17, or macOS 14 on Apple silicon, and Xcode 16 | [Guide]({{ site.repo }}/blob/main/apple/README.md#use-it-in-your-app) | [App]({{ site.repo }}/tree/main/examples/apple) |
| Windows and Linux | C# | .NET 10 | [Guide]({{ site.repo }}/blob/main/dotnet/WakeDog/README.nuget.md) | [Program]({{ site.repo }}/tree/main/examples/dotnet) |

</div>

For other languages on a computer, a script can read the output of the `listen` command on [Mac]({{ '/mac/' | relative_url }}#react-to-a-wake-word-in-a-script), [Windows]({{ '/windows/' | relative_url }}#react-to-a-wake-word-in-a-script) and [Linux]({{ '/linux/' | relative_url }}#react-to-a-wake-word-in-a-script).

## Kotlin, for Android

```kotlin
val listener = WakeWordListener(context, WakeWord.fromAsset(context, "my_word.onnx")) { detection ->
    Log.i("Example", "Heard ${detection.word}")
}
listener.start()
```

## Swift, for iOS and macOS

```swift
let model = Bundle.main.url(forResource: "my_word", withExtension: "onnx")!
let listener = try WakeWordListener(WakeWord(model)) { detection in
    print("Heard \(detection.word)")
}
listener.start()
```

## C#, for Windows and Linux

```csharp
using var listener = new WakeWordListener(new WakeWord("my_word.onnx"));
listener.Detected += detection => Console.WriteLine($"Heard {detection.Word}");
listener.Start();
```

## Get a word model

The libraries contain no words. [Train a model from a word that you type]({{ '/custom-wake-word/' | relative_url }}), or [take one that someone shared]({{ '/custom-wake-word/' | relative_url }}#use-a-word-that-someone-shared). They follow [openWakeWord's]({{ '/openwakeword/' | relative_url }}) method, so its word models in ONNX format work too.

## Can I use it in a commercial app?

The libraries are under the Apache License 2.0, which allows it. Every word model has its own license. Those that you train with WakeDog's tool are marked Apache 2.0, and openWakeWord's ready-made ones, such as "hey jarvis", are for non-commercial use only.

## Good to know

- **Your own audio**: `WakeWordDetector` takes audio that your app already has and leaves the microphone to you.
- **In the background**: Android and iOS limit when an app may listen. The [Android]({{ '/android/' | relative_url }}#what-android-allows) and [iPhone]({{ '/iphone/' | relative_url }}#what-ios-allows) pages explain the limits.
- **Accuracy**: the automated tests use synthetic speech. How well a word works with real voices depends on its model, so try it with yours.

Looking for a different engine? See the [comparison]({{ '/compare/' | relative_url }}).
