"""Speaks text with Supertonic 3, in many more voices than the ten it comes with."""

import os
from concurrent.futures import ProcessPoolExecutor
from dataclasses import dataclass
from multiprocessing import get_context
from pathlib import Path

import numpy as np

from .sources import resample

PRESETS = 10
# One woman and one man that training never hears, to measure voices the model has not met.
HELD_OUT = (4, 9)
STYLE = 50 * 256
DURATION = 8 * 16


@dataclass(frozen=True)
class Line:
    text: str
    language: str
    voice: int
    speed: float
    steps: int


def make_voices(source: Path, target: Path, count: int, held_out: bool, rng) -> None:
    """Writes a voice file with [count] made-up voices.

    A model that hears only the ten presets learns those people rather than the word. So the
    voices to train on are not just mixes of presets: they are pushed past them and shaken up,
    which the voice survives surprisingly well. The held-out voices are nearly plain presets that
    the training voices are not made from.
    """
    raw = source.read_bytes()
    header = np.frombuffer(raw[:48], "<i8").copy()
    if header.tolist() != [PRESETS, 50, 256, PRESETS, 8, 16]:
        raise RuntimeError(f"unexpected voice file format: {header.tolist()}")
    values = np.frombuffer(raw[48:], "<f4")
    style = values[: PRESETS * STYLE].reshape(PRESETS, STYLE)
    duration = values[PRESETS * STYLE :].reshape(PRESETS, DURATION)
    known = [i for i in range(PRESETS) if i not in HELD_OUT]

    def mix() -> np.ndarray:
        weights = np.zeros((count, PRESETS))
        weights[:, known] = rng.dirichlet([0.5] * len(known), count)
        return weights

    if held_out:
        share = rng.uniform(0.7, 1.0, count)[:, None]
        weights = mix() * (1 - share)
        weights[np.arange(count), np.resize(HELD_OUT, count)] = share[:, 0]
        styles, durations = weights @ style, weights @ duration
    else:
        middle = np.isin(np.arange(PRESETS), known) / len(known)
        styles = (middle + (mix() - middle) * rng.uniform(1, 4, (count, 1))) @ style
        spread = style[known].std(axis=0)
        styles += rng.standard_normal(styles.shape) * spread * rng.uniform(0, 1.5, (count, 1))
        durations = mix() @ duration
    header[0] = header[3] = count
    target.write_bytes(header.tobytes() + styles.astype("<f4").tobytes() + durations.astype("<f4").tobytes())


_tts = None


def _open(folder: str, voices: str) -> None:
    global _tts
    import sherpa_onnx

    path = Path(folder)
    _tts = sherpa_onnx.OfflineTts(
        sherpa_onnx.OfflineTtsConfig(
            model=sherpa_onnx.OfflineTtsModelConfig(
                supertonic=sherpa_onnx.OfflineTtsSupertonicModelConfig(
                    duration_predictor=str(path / "duration_predictor.int8.onnx"),
                    text_encoder=str(path / "text_encoder.int8.onnx"),
                    vector_estimator=str(path / "vector_estimator.int8.onnx"),
                    vocoder=str(path / "vocoder.int8.onnx"),
                    tts_json=str(path / "tts.json"),
                    unicode_indexer=str(path / "unicode_indexer.bin"),
                    voice_style=voices,
                ),
                num_threads=1,
            )
        )
    )


def _speak(line: Line) -> np.ndarray:
    import sherpa_onnx

    config = sherpa_onnx.GenerationConfig()
    config.sid, config.speed, config.num_steps = line.voice, line.speed, line.steps
    config.extra = {"lang": line.language}
    audio = _tts.generate(line.text, config)
    return trim(resample(np.asarray(audio.samples, np.float32), audio.sample_rate, 16_000))


def trim(audio: np.ndarray, floor_db: float = -38) -> np.ndarray:
    """Cuts the silence before and after speech, so that the end of the word is known."""
    frame = 160
    count = len(audio) // frame
    if count == 0:
        return audio[:0]
    level = np.sqrt((audio[: count * frame].reshape(count, frame) ** 2).mean(axis=1))
    loud = np.flatnonzero(level > max(level.max(), 1e-4) * 10 ** (floor_db / 20))
    if len(loud) == 0:
        return audio[:0]
    return audio[loud[0] * frame : (loud[-1] + 1) * frame]


def accents(text: str, language: str) -> list[str]:
    """Languages in which the voice reads [text] with an accent but still says the same thing.

    Told to speak Korean, it reads English letters as English with a Korean accent. Languages that
    share the text's own letters are left out, since German would read "claude" as "clowde".
    """
    latin = any("a" <= letter <= "z" for letter in text.casefold())
    others = ["ko", "ja", "hi"] if latin else ["en"]
    return ["na", *(other for other in others if other != language)]


def make_lines(texts: list[str], language: str, voices: int, accented: float, rng) -> list[Line]:
    """Assigns every text a random voice, speed and, for a share of [accented], an accent."""
    lines = []
    for text in texts:
        spoken = str(rng.choice(accents(text, language))) if rng.random() < accented else language
        # Fewer than about 6 steps makes this voice mumble.
        lines.append(Line(text, spoken, int(rng.integers(voices)), float(rng.uniform(0.75, 1.35)), int(rng.integers(6, 10))))
    return lines


def speak(lines: list[Line], folder: Path, voices: Path, progress) -> list[np.ndarray]:
    workers = os.cpu_count() or 1
    with ProcessPoolExecutor(workers, get_context("spawn"), _open, (str(folder), str(voices))) as pool:
        return list(progress(pool.map(_speak, lines, chunksize=8), len(lines)))
