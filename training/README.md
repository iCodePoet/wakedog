# Training tool

Type a word and get a wake word model for WakeDog. You don't have to record anything.

```
"hey claude" → spoken in many voices → mixed with noise and echo → training → hey_claude.onnx + hey_claude.json
```

## Usage

### On your computer

You need Python 3.11 or newer. No GPU is needed.

```sh
cd training
python -m venv .venv && . .venv/bin/activate      # Windows: .venv\Scripts\activate
pip install -r requirements.txt
python -m wakedog_train "hey claude" --language en
python -m wakedog_train "헤이 클로드" --language ko --id hey_claude_ko
```

The results go into `output/`. Copy the `.onnx` file to your phone and import it in the app.

The first run downloads about 2 GB of speech for each language, and keeps it in `~/.cache/wakedog`. Set the `WAKEDOG_CACHE` environment variable to use another folder. A word that is not English needs two languages, its own and English, since the model has to ignore ordinary speech in both.

On a 4-core machine without a GPU, a word takes about 15 to 20 minutes. The first word in a language takes longer, because of the download and because its speech data has to be processed once.

### On Colab

[Open the notebook in Colab](https://colab.research.google.com/github/iCodePoet/wakedog/blob/main/training/train.ipynb) and run it from top to bottom. You need a Google account, but nothing to install and nothing to pay.

It is slower than your own computer, because the free machines have only two processor cores. "hey claude" took 2 hours and 10 minutes, including the download. A word that is not English takes longer, since it needs two languages. Keep the tab open until it finishes, and download the model right away, because Colab deletes the files when the session ends.

### Useful options

| Option | Meaning |
| --- | --- |
| `--id` | File name in `a-z`, `0-9` and `_`. Required when the word has other letters |
| `--say "hey clawed"` | Another spelling, for when the voice mispronounces the word |
| `--negative "hey cloud"` | A phrase that sets it off by mistake. Can be repeated |
| `--contributor octocat` | Your GitHub name, to be shown as the maker if you share the model |
| `--clips`, `--steps` | How many recordings to make and how long to train |

### Checking with a recording

See how a model scores a recording before you put it on a phone:

```sh
python -m wakedog_train.score output/hey_claude.onnx my_voice.wav
```

## Output

| File | Contents |
| --- | --- |
| `<id>.onnx` | The model to import in the app |
| `<id>.json` | The manifest described in the [shared spec](../spec/README.md). The app does not read it yet, so set the recommended threshold (`recommendedThreshold`) in the app yourself |
| `<id>.report.json` | Test results |

## Sharing your model

If the word works for you, others may want it too. Add it to [WakeDog models](https://github.com/iCodePoet/wakedog-models), the shared collection. Its [guide](https://github.com/iCodePoet/wakedog-models/blob/main/CONTRIBUTING.md) explains which files to send. Every model there is measured again with the same test, so your report file is not needed.

## Test results

Made with the default settings. The voices, speech and noise in this table were not used in training.

| Word | Threshold | Detected, quiet | Detected, with noise | Triggered by similar phrases | False alarms, real speech |
| --- | --- | --- | --- | --- | --- |
| "헤이 클로드" (Korean) | 0.50 | 93% | 84% | 3.0% | 0 in 3.1 hours |
| "일반적으로" (Korean) | 0.50 | 94% | 87% | 3.5% | 1 in 3.1 hours |
| "hey claude" (English) | 0.65 | 75% | 57% | 0.5% | 2 in 1.8 hours |
| "marvin" (English) | 0.95 | 47% | 29% | 0.0% | 0 in 1.8 hours |

The detection columns use two synthetic voices that the training voices are not made from, so they are not a forecast for real people. Three more checks put them in context:

- **Real people, English**: "marvin" detected 80% of 600 recordings of people saying it, and none of 800 recordings of other words (Speech Commands). The 600 recordings also guided the design of this tool, so expect somewhat less for a new word.
- **Real people, Korean**: "일반적으로" ("generally"), said in the middle of fluent sentences, was detected in 21 of 30 recordings (FLEURS).
- **Next to an official model**: with the same two voices and 109 British ones from another synthesizer, "hey claude" detected 71% (0.6 false alarms per hour on 8 hours of Korean speech) and openWakeWord's own "hey jarvis" 78% (0.3 per hour).

What this does not show is how well a model hears you through a phone's microphone. That has not been measured.

Short single words are the hardest. "marvin" needs a threshold of 0.95 because it is so close to "marble" and "marvelled". Prefer two words or at least three syllables, with sounds that are rare in everyday speech.

## How it works

1. **Speaking**: [Supertonic 3](https://github.com/supertone-inc/supertonic) says the word 2,000 times. It has only ten voices, so eight of them are mixed and distorted into 500, and some of the recordings get a foreign accent. The other two voices are kept for testing.
2. **Similar phrases**: parts of the word ("hey"), real words that look alike ("they cloud") and words with changed sounds are spoken too, as examples of what is not the word.
3. **Real speech and noise**: about 7 hours per language of people reading sentences, and noise, are also examples of what is not the word. Sentences that contain the word are left out.
4. **Mixing**: random room echo, microphone differences, noise, other people talking, and volume.
5. **Training**: sound becomes embeddings in exactly the way the app does it, then three small neural networks learn from them and their scores are averaged. Only this last stage is trained, which is why no GPU is needed.
6. **Threshold**: the lowest score that gives at most one false alarm on real speech and noise that training did not use.

## Licenses

The code in this folder is under Apache 2.0. A trained model also depends on what it was made from:

| Ingredient | License | Notes |
| --- | --- | --- |
| [Mel and embedding models](../spec/models/README.md) | Apache 2.0 | The embedding model is converted from Google's |
| Supertonic 3 voice (Supertone) | code MIT, model OpenRAIL-M | Claims no rights in the generated audio, but forbids some uses, such as impersonation and breaking the law |
| FLEURS speech (Google) | CC BY 4.0 | Attribution |
| Speech Commands noise (Google) | CC BY 4.0 | Attribution |

None of these is limited to non-commercial use, so the manifest says **Apache 2.0** and names them in `attribution`. Keep that text when you share the model, and don't use it for what the license of the voice forbids. It is your model, so you can choose another license by editing the manifest.

How far the terms of the ingredients carry over to a trained model is legally unsettled, and this is not legal advice. The English voices of Piper are not used, because they started from the Lessac recordings, which are licensed for research only.

Models that this tool made before it used these mel and embedding models are marked CC BY-NC-SA 4.0. Train again to get one marked Apache 2.0.

## Tests

```sh
pip install pytest
python -m pytest tests
```

They check, among other things, that this tool scores the [reference audio](../spec/testdata) as the app does, and that exported models follow the spec. They don't download the voice or the speech data.
