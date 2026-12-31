---
title: "Make a custom wake word without recording anything"
description: "Train a custom wake word model from a word you type, in English or Korean, on a normal computer without a GPU. Steps, test results and tips for a good word."
permalink: /custom-wake-word/
nav: Your own word
nav_order: 6
---
# Make a custom wake word

Type a word, and WakeDog's training tool speaks it in many synthetic voices and trains a model from them. You don't record anything, and you don't need a GPU. The result is an `.onnx` file for the Android, iPhone, Mac, Windows and Linux apps.
{: .lead}

## Use a word that someone shared

You may not have to train anything. [WakeDog models](https://github.com/iCodePoet/wakedog-models#words) is a collection of wake words that people made and shared. It measures every word in the same way and gives it a grade, so you can compare them before you download one. In the app, choose **Show words that others shared** to see the list and download from it. Version 0.1.1 for Android does not have that list yet. There, open the word's folder on GitHub, download the `.onnx` file and [import it](#put-it-on-your-phone-or-computer).

## Choose a word

Prefer two words, or at least three syllables, with sounds that are rare in everyday speech. "hey claude" works better than a short single word. In our tests, "marvin" was hard because it sounds so close to "marble" and "marvelled".

## Train it

You need Python 3.11 or newer. On Linux or a Mac:

```sh
git clone https://github.com/iCodePoet/wakedog.git
cd wakedog/training
python -m venv .venv && . .venv/bin/activate
pip install -r requirements.txt
python -m wakedog_train "hey claude" --language en
```

On Windows, activate the environment with `.venv\Scripts\activate`.

The first run downloads about 2 GB of speech for each language. After that, a word takes about 15 to 20 minutes on a 4-core machine.

### In the browser, with Google Colab

To train without installing anything, [open the notebook in Colab](https://colab.research.google.com/github/iCodePoet/wakedog/blob/main/training/train.ipynb) and run it from top to bottom. It is free and needs a Google account. An English word takes a little over two hours, and other languages take longer. Keep the tab open, and download the model as soon as it is done, because Colab deletes the files when the session ends.

### Korean wake words

Use `--language ko`, and give the file a name in English letters:

```sh
python -m wakedog_train "헤이 클로드" --language ko --id hey_claude_ko
```

The tool also learns from English speech, so that the model ignores both languages.

## Put it on your phone or computer

1. Copy the `.onnx` file to the device. The training tool puts it in the `output/` folder.
2. Import the file in WakeDog (on Linux you can also use `wakedog import`). In version 0.1.1 for Android, download any ready-made word first.
3. Set the sensitivity to the recommended threshold (`recommendedThreshold`) in the `.json` file next to it.

## How well does it work?

These are results with synthetic voices, speech and noise that were not used in training:

<div class="scroll" markdown="1">

| Word | Detected, quiet | Detected, with noise | False alarms on real speech |
| --- | --- | --- | --- |
| "헤이 클로드" (Korean) | 93% | 84% | 0 in 3.1 hours |
| "일반적으로" (Korean) | 94% | 87% | 1 in 3.1 hours |
| "hey claude" (English) | 75% | 57% | 2 in 1.8 hours |
| "marvin" (English) | 47% | 29% | 0 in 1.8 hours |

</div>

They are not a forecast for real people. In a check with recordings of real people, "marvin" was detected in 80% of 600. How well a model hears you through a phone's microphone has not been measured. The [training guide]({{ site.repo }}/blob/main/training/README.md#test-results) explains every number.

## If it reacts too often or too rarely

- **It mispronounces your word**: give another spelling with `--say "hey clawed"`.
- **A similar phrase sets it off**: add that phrase with `--negative "hey cloud"` and train again.
- **It misses you**: raise the sensitivity in the app.

## Use it in your own app

The same `.onnx` file works in [WakeDog's libraries]({{ '/library/' | relative_url }}) for Kotlin, Swift and C#.

## Share your word

If your word works well for you, others may want it too. The [contribution guide](https://github.com/iCodePoet/wakedog-models/blob/main/CONTRIBUTING.md) shows how to add it to the collection. You can do everything in the browser, with a GitHub account.

## Can I use my word commercially?

The training tool marks your word as Apache 2.0, a license that allows commercial use. The voice that speaks the training examples forbids some uses, such as impersonation, and two of the data sets ask for attribution, which the tool writes into the model's `.json` file. The [license notes]({{ site.repo }}/blob/main/training/README.md#licenses) list everything a model is made from. They are not legal advice.

Words from openWakeWord, such as "hey jarvis", are for non-commercial use only.
