"""Plays recordings to a word model and prints how sure it was, as the app would hear them."""

import argparse

import numpy as np

from .features import CHUNK, Features, score, session, to_pcm
from .sources import base_models, read_wav


def main() -> None:
    parser = argparse.ArgumentParser(prog="python -m wakedog_train.score", description=__doc__)
    parser.add_argument("model", help="word model (.onnx)")
    parser.add_argument("audio", nargs="+", help="recordings to check (wav, flac, ogg, mp3)")
    parser.add_argument("--threshold", type=float, default=0.5)
    args = parser.parse_args()
    features, model = Features(base_models(), 2), session(args.model)
    for path in args.audio:
        # Silence on both sides, so that short recordings fill the model's input.
        audio = np.pad(read_wav(path), (32_000, 16_000))
        scores = score(model, features(to_pcm(audio)))
        best = int(scores.argmax())
        verdict = "detected" if scores[best] >= args.threshold else "not detected"
        at = max(0.0, (best + 1) * CHUNK / 16_000 - 2)
        print(f"{scores[best]:.3f}  {verdict:<12}  at {at:5.1f} s  {path}")


if __name__ == "__main__":
    main()
