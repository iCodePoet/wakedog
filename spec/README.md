# WakeDog shared spec v1

The contract that the Android, Mac, iPhone, Windows and Linux apps, the training tool and any future platform follow. Nothing in here is specific to one platform.

| File | Contents |
| --- | --- |
| `catalog.json` | Word models that the app can download directly |
| [`models/`](models/) | The mel and embedding models, which every word needs |
| `testdata/` | Synthetic speech, and reference scores computed in Python |

## Terms

- **Mel spectrogram**: a table of how strong each pitch range is over time. Speech models read this table instead of the raw waveform.
- **Embedding**: 96 numbers that summarize a short stretch of sound. Sounds that are alike get similar numbers.
- **Word model**: a small model that looks at the most recent embeddings and gives a score from 0 to 1 for how likely it is that the word was just said. There is one per word.

## Detection pipeline (`openwakeword-v1`)

The input is 16 kHz, mono, 16-bit audio, processed in chunks of 80 ms (1,280 samples).

1. Put the previous 480 samples in front of the current 1,280. The first chunk has nothing before it, so use it as is. Convert the samples to floats at their 16-bit integer scale, without normalizing them to -1 to 1.
2. Feed them to the mel model as `[1, samples]` and apply `value / 10 + 2` to every output value. Each frame has 32 bins, and every 80 ms gives 8 frames (the first chunk gives 5).
3. Feed the latest 76 frames to the embedding model as `[1, 76, 32, 1]` to get 96 numbers. At the start, all 76 frames are filled with 1.
4. Feed the latest N embeddings to the word model as `[1, N, 96]` to get one score. Read N from the word model's input shape. Until there are N embeddings, the score is 0.
5. The word is detected when `triggerFrames` chunks in a row score `threshold` or higher. The same word is then not detected again for `cooldownMs`.

Steps 1 to 3 are shared by all words, so compute them only once. The mel and embedding models are the two files in [`models/`](models/). Ship them with the app or library.

Given the audio in `testdata/`, a new implementation must match every per-chunk score in `golden_scores.json` to within 0.001. The test audio was made with espeak-ng.

## Word model file

- ONNX format, in a single file
- One input: float32 `[1, N, 96]`, where N is a fixed number from 1 to 256
- One output: a single float32 value from 0 to 1

## Model manifest

A JSON file that goes with the model. The training tool must produce both the `.onnx` file and this file. The apps import only the `.onnx` file for now and write the manifest themselves.

```json
{
  "schemaVersion": 1,
  "id": "hey_claude",
  "displayName": "hey claude",
  "language": "en",
  "pipeline": "openwakeword-v1",
  "file": { "name": "hey_claude.onnx", "sha256": "…", "sizeBytes": 123456, "url": "https://…" },
  "recommendedThreshold": 0.5,
  "license": { "id": "Apache-2.0", "name": "Apache License 2.0", "url": "https://…", "nonCommercial": false },
  "attribution": "Author name",
  "contributor": "octocat",
  "source": "https://…"
}
```

- `id`: 1 to 64 lowercase English letters, digits and underscores. It is also used as a file name.
- `file.url`, `language`, `license`, `attribution`, `contributor` and `source` are optional. For a model you trained yourself, take the licenses of the speech synthesizer and the training data into account when you fill in `license`.
- `contributor` is the GitHub name of the person who shares the model, without the `@`. Leave it out to stay unnamed.
- Ignore unknown fields. Raise `schemaVersion` only for changes that alter the meaning, and reject unknown versions.

## List of shared models

People share models in [WakeDog models](https://github.com/iCodePoet/wakedog-models). Its list, at `https://raw.githubusercontent.com/iCodePoet/wakedog-models/main/index.json`, is updated automatically:

```json
{ "schemaVersion": 1, "words": [ … ] }
```

Every entry in `words` is a manifest with `file.url`, `language`, `license` and `attribution` filled in, plus `quality` with the test results. [Its README](https://github.com/iCodePoet/wakedog-models#for-developers) describes `quality`, which is only in this list. `contributor`, if present, is the GitHub name of the person who shared the word. Because others wrote these models, an app has to:

- fetch the list only when the user asks for it
- skip entries it can't read instead of rejecting the whole list
- show who made the model, its license and its results before downloading it
- accept only `https` addresses, stop at `sizeBytes`, and compare the SHA-256
- check the model as it does an imported file before using it

## Settings file

```json
{
  "schemaVersion": 1,
  "words": [{ "modelId": "hey_jarvis", "enabled": true, "threshold": 0.5 }],
  "triggerFrames": 1,
  "cooldownMs": 2000
}
```

A lower `threshold` is more sensitive.

## Model licenses

- **Mel and embedding models**: Apache 2.0. WakeDog builds them itself, from a formula and from Google's speech_embedding. [`models/README.md`](models/README.md) has the details.
- **openWakeWord's word models** (hey jarvis and the others in `catalog.json`): the openWakeWord README lists them as CC BY-NC-SA 4.0, for non-commercial use only. It explains that this is because the training data includes data with unclear licensing. They stay out of the repository and the app packages, and an app shows the license before it downloads one.
- **Words made with the [training tool](../training/README.md#licenses)**: the tool marks them as Apache 2.0.
- **Words that others shared**: each has its own license, in its manifest.

This describes the licenses that the authors state. It is not legal advice.
