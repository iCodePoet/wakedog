# Shared models

The two models that every wake word needs. They are part of the detection engines, so the apps don't download them.

| File | What it does | Where it comes from |
| --- | --- | --- |
| `melspectrogram.onnx` | Turns audio into a mel spectrogram | A formula, written as an ONNX model. It has no trained values |
| `embedding_model.onnx` | Turns the mel spectrogram into embeddings | The trained values of Google's [speech_embedding](https://www.kaggle.com/models/google/speech-embedding), which Google publishes under Apache 2.0 ([paper](https://arxiv.org/abs/2002.01322)) |

Both files are under the [Apache License 2.0](../../LICENSE).

[`scripts/build-shared-models.py`](../../scripts/build-shared-models.py) makes them. It uses no openWakeWord model file, but follows the design of openWakeWord's two shared models, so word models made for openWakeWord give the same scores: with the test recordings, the largest difference was 0.000002.

## Changes to Google's model

- Converted from TensorFlow to ONNX.
- Each batch normalization is merged into the convolution before it, which gives the same result with fewer steps.
- It takes a finished mel spectrogram instead of audio, on the scale that openWakeWord uses.
- The activation after the first convolution is left out, as in openWakeWord's version.

[`apple/Sources/WakeDogCore/Models`](../../apple/Sources/WakeDogCore/Models) has copies, because a Swift package cannot use files from outside its folder. A test checks that they are the same.
