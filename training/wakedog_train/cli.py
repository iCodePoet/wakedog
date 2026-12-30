"""From a word to a model: python -m wakedog_train "hey claude" --language en"""

import argparse
import json
import re
import time
from pathlib import Path

import numpy as np

from . import phrases, sources, voices
from .features import session

TRAIN_VOICES = 500
TEST_VOICES = 60


def main() -> None:
    parser = argparse.ArgumentParser(prog="python -m wakedog_train", description="Makes a wake word model from text.")
    parser.add_argument("phrase", help='the wake word, such as "hey claude" or "헤이 클로드"')
    parser.add_argument("--language", required=True, choices=sorted(sources.FLEURS_LOCALES), help="the language it is spoken in, such as en or ko")
    parser.add_argument("--id", help="file name in a-z, 0-9 and _, such as hey_claude_ko. Needed if the word has other letters")
    parser.add_argument("--say", action="append", default=[], help="another spelling for the voice to read. Can be repeated")
    parser.add_argument("--negative", action="append", default=[], help="a similar phrase that must not trigger. Can be repeated")
    parser.add_argument("--negative-language", action="append", choices=sorted(sources.FLEURS_LOCALES),
                        help="language of ordinary speech that must not trigger. Default: the word's language and English")
    parser.add_argument("--contributor", help="your GitHub name, to be shown as the maker if you share the model")
    parser.add_argument("--clips", type=int, default=2000, help="how many times to speak the wake word (default 2000)")
    parser.add_argument("--steps", type=int, default=1500, help="training steps for each model (default 1500)")
    parser.add_argument("--seed", type=int, default=0)
    parser.add_argument("--output", type=Path, default=Path("output"))
    args = parser.parse_args()
    model_id = args.id or re.sub(r"[^a-z0-9]+", "_", args.phrase.lower()).strip("_")
    if not re.fullmatch(r"[a-z0-9_]{1,64}", model_id) or (not args.id and not args.phrase.isascii()):
        parser.error("choose a file name in a-z, 0-9 and _ with --id, such as --id hey_claude_ko")
    if args.contributor and not re.fullmatch(r"[A-Za-z0-9](?:-?[A-Za-z0-9]){0,38}", args.contributor):
        parser.error("--contributor must be a GitHub name, such as octocat")
    if args.clips < 100 or args.steps < 100:
        parser.error("--clips and --steps must be at least 100")
    build(args, model_id)


def progress(items, total: int):
    started = last = time.time()
    for done, item in enumerate(items, 1):
        yield item
        now = time.time()
        if now - last > 20 or done == total:
            print(f"  {done}/{total}  ({now - started:.0f} s)", flush=True)
            last = now


def build(args, model_id: str) -> None:
    # Imported here so that --help and mistakes in the arguments answer at once.
    from . import model as training
    from .data import Builder, Windows

    started = time.time()
    rng = np.random.default_rng(args.seed)
    languages = list(dict.fromkeys(args.negative_language or [args.language, "en"]))
    says = [args.phrase, *args.say]

    print("1/5 Getting the models and data", flush=True)
    models = sources.base_models()
    tts = sources.tts_dir()
    sources.noise_clips()
    targets = [sources.normalize_text(text) for text in says]
    speech = {"train": [], "dev": [], "test": []}
    for language in languages:
        for split, found in sources.fleurs(language).items():
            # Real speech is used as "not the word", so sentences that contain it have to go.
            speech[split] += [u.path for u in found if not any(t in sources.normalize_text(u.text) for t in targets)]
            if language == args.language and split == "train":
                vocabulary = phrases.word_list([u.text for u in found])

    print("2/5 Speaking", flush=True)
    work = sources.cache_dir() / "voices"
    work.mkdir(parents=True, exist_ok=True)
    known, new = work / f"known-{args.seed}.bin", work / f"new-{args.seed}.bin"
    voices.make_voices(tts / "voice.bin", known, TRAIN_VOICES, False, rng)
    voices.make_voices(tts / "voice.bin", new, TEST_VOICES, True, rng)

    def record(texts: list[str], held_out: bool) -> list[np.ndarray]:
        file, count = (new, TEST_VOICES) if held_out else (known, TRAIN_VOICES)
        lines = voices.make_lines(texts, args.language, count, 0 if held_out else 0.4, rng)
        clips = voices.speak(lines, tts, file, progress)
        return [clip for clip in clips if len(clip) > 1600]

    def wake_words(count: int, held_out: bool) -> list[np.ndarray]:
        variants = [v for text in says for v in phrases.spoken_variants(text)]
        clips = record([str(rng.choice(variants)) for _ in range(count)], held_out)
        # The voice now and then skips or repeats words, which shows as an odd length.
        middle = np.median([len(c) for c in clips])
        return [c for c in clips if 0.5 * middle < len(c) < 1.9 * middle]

    def similar(count: int, held_out: bool) -> list[np.ndarray]:
        texts = phrases.lookalikes(args.phrase, vocabulary, count, rng)
        for i, text in enumerate(np.resize(args.negative, count // 4) if args.negative else []):
            texts[i] = str(text)
        return record(texts, held_out)

    checks = max(100, args.clips // 10)
    clips = {
        "positive": wake_words(args.clips, False), "similar": similar(args.clips // 2, False),
        "test": wake_words(checks, True), "test_similar": similar(checks, True),
    }
    longest = float(np.quantile([len(c) for c in clips["positive"]], 0.98)) / 16_000 / 0.9
    frames = training.window_frames(longest)

    print("3/5 Turning sound into embeddings", flush=True)
    talkers = [speech["train"][i] for i in rng.choice(len(speech["train"]), 100, replace=False)]
    builder = Builder(models, talkers, progress)
    try:
        positive = builder.spoken(clips["positive"], frames, 8, 1)
        lookalike = builder.spoken(clips["similar"], frames, 5, 2)
        cut = builder.spoken(clips["positive"], frames, 1, 3, "cut")
        test_quiet = builder.spoken(clips["test"], frames, 1, 5, "quiet")
        test_mixed = builder.spoken(clips["test"], frames, 1, 5)
        test_similar = builder.spoken(clips["test_similar"], frames, 1, 6)
        real = Windows.join(
            builder.real(speech["train"], 7, True) + builder.real(speech["train"], 107, True) + builder.sounds(90, 8),
            frames,
        )
        dev_negative = Windows.join(builder.real(speech["dev"], 9, False) + builder.sounds(10, 10), frames)
        test_speech = Windows.join(builder.real(speech["test"], 11, False), frames)
        test_sounds = Windows.join(builder.sounds(10, 12), frames)
    finally:
        builder.close()

    print("4/5 Training", flush=True)
    trained = training.train(positive, lookalike, cut, real, frames, args.steps, args.seed)
    threshold = training.pick_threshold(dev_negative, training.predict(trained, dev_negative, frames))

    print("5/5 Saving and testing", flush=True)
    args.output.mkdir(parents=True, exist_ok=True)
    path = args.output / f"{model_id}.onnx"
    training.export(trained, frames, path)
    verify_export(path, trained, test_mixed, frames)

    def heard(windows) -> float:
        scores = training.predict(trained, windows, frames)
        return float((training.best_per_clip(windows, scores) >= threshold).mean())

    def alarms(windows) -> dict:
        count = training.false_alarms(windows, training.predict(trained, windows, frames), threshold)
        return {"count": count, "hours": round(windows.seconds / 3600, 2)}

    report = {
        "phrase": args.phrase, "language": args.language, "threshold": threshold, "inputFrames": frames,
        "syntheticRecallQuiet": round(heard(test_quiet), 4),
        "syntheticRecallMixed": round(heard(test_mixed), 4),
        "similarPhraseFalseRate": round(heard(test_similar), 4),
        "realSpeechFalseAlarms": alarms(test_speech),
        "noiseFalseAlarms": alarms(test_sounds),
        "negativeLanguages": languages, "clips": args.clips, "steps": args.steps, "seed": args.seed,
        "minutes": round((time.time() - started) / 60, 1),
    }
    write_json(args.output / f"{model_id}.report.json", report)
    write_json(args.output / f"{model_id}.json", manifest(model_id, args, path, threshold))
    print(summary(report, path))


def verify_export(path: Path, trained, windows, frames: int) -> None:
    """Checks that the exported file follows spec/README.md and scores like the trained model."""
    from . import model as training

    opened = session(path)
    entry, out = opened.get_inputs(), opened.get_outputs()
    if len(entry) != 1 or entry[0].shape != [1, frames, 96] or len(out) != 1:
        raise RuntimeError(f"the exported model does not follow the spec: {entry[0].shape}")
    picks = np.arange(0, len(windows.ends), max(1, len(windows.ends) // 50))
    expected = training.predict(trained, windows, frames)[picks]
    actual = [opened.run(None, {entry[0].name: training.gather(windows, picks[i : i + 1], frames).numpy()})[0].item()
              for i in range(len(picks))]
    if np.abs(expected - actual).max() > 1e-3:
        raise RuntimeError("the exported model scores differently from the trained one")


def manifest(model_id: str, args, path: Path, threshold: float) -> dict:
    return {
        "schemaVersion": 1,
        "id": model_id,
        "displayName": args.phrase,
        "language": args.language,
        "pipeline": "openwakeword-v1",
        "file": {"name": path.name, "sha256": sources.sha256(path), "sizeBytes": path.stat().st_size},
        "recommendedThreshold": threshold,
        # Trained on the output of openWakeWord's embedding model, so its license is assumed to
        # carry over. training/README.md explains this.
        "license": {
            "id": "CC-BY-NC-SA-4.0",
            "name": "Creative Commons Attribution-NonCommercial-ShareAlike 4.0",
            "url": "https://creativecommons.org/licenses/by-nc-sa/4.0/",
            "nonCommercial": True,
        },
        "attribution": "Trained with WakeDog. Embeddings: openWakeWord (David Scripka) and Google. "
                       "Voice: Supertonic 3 (Supertone). Real speech: FLEURS (Google, CC BY 4.0). "
                       "Noise: Speech Commands (Google, CC BY 4.0).",
        **({"contributor": args.contributor} if args.contributor else {}),
    }


def write_json(path: Path, value: dict) -> None:
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def summary(report: dict, path: Path) -> str:
    speech, noise = report["realSpeechFalseAlarms"], report["noiseFalseAlarms"]
    return f"""
Done: {path} ({report['minutes']} minutes)
  recommended threshold    {report['threshold']:.2f}
  detected, quiet room     {report['syntheticRecallQuiet']:.1%}  (synthetic voices not used in training)
  detected, with noise     {report['syntheticRecallMixed']:.1%}
  similar phrases          {report['similarPhraseFalseRate']:.1%} triggered it by mistake
  real people talking      {speech['count']} false alarms in {speech['hours']} hours
  noise and music          {noise['count']} false alarms in {noise['hours']} hours
This says nothing about your own voice and microphone yet. Try it on your phone.
If it works well, share it: https://github.com/iCodePoet/wakedog-models/blob/main/CONTRIBUTING.md"""
