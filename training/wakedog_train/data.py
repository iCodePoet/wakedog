"""Builds training examples, as embeddings, from recordings."""

import os
from concurrent.futures import ProcessPoolExecutor
from dataclasses import dataclass
from multiprocessing import get_context

import numpy as np

from . import augment
from .features import CHUNK, WARMUP, Features, to_pcm
from .sources import cache_dir, noise_clips, read_wav

# A detection may come up to three chunks (0.24 seconds) after the word ends.
ENDINGS = 3

_state = {}


@dataclass
class Windows:
    """Embeddings in a row, and the positions where a full window of [frames] of them ends."""

    embeddings: np.ndarray
    ends: np.ndarray
    clips: np.ndarray  # which recording each end belongs to
    seconds: float

    @staticmethod
    def join(parts: list[np.ndarray], frames: int) -> "Windows":
        ends, clips, offset = [], [], 0
        for index, part in enumerate(parts):
            valid = np.arange(offset + frames - 1, offset + len(part))
            ends.append(valid)
            clips.append(np.full(len(valid), index))
            offset += len(part)
        return Windows(
            np.concatenate(parts), np.concatenate(ends), np.concatenate(clips),
            sum(len(p) + WARMUP for p in parts) * CHUNK / augment.RATE,
        )


def _open(models: dict, talkers: list) -> None:
    _state["features"] = Features(models)
    _state["noises"] = noise_clips()
    _state["talkers"] = [read_wav(path) for path in talkers]


def _talker(length: int, rng) -> np.ndarray:
    clips = _state["talkers"]
    return augment.fit(clips[rng.integers(len(clips))], length, rng)


def _noise(rng):
    return lambda length: augment.background(length, _state["noises"], lambda n: _talker(n, rng), rng)


def _spoken(job) -> np.ndarray:
    """One recording placed so that the last [ENDINGS] windows end just after the speech does.

    The kind is "mixed" for all sorts of places, "quiet" for no other sounds, or "cut" for only
    the first part of the word.
    """
    speech, frames, seed, kind = job
    rng = np.random.default_rng(seed)
    if kind == "cut":
        speech = speech[: int(len(speech) * rng.uniform(0.25, 0.55))]
    speech = augment.change_speaker(speech, rng)
    length = (WARMUP + frames + ENDINGS - 1) * CHUNK
    end = length - (ENDINGS - 1) * CHUNK - int(rng.integers(CHUNK))
    speech = speech[-end:]
    audio = np.zeros(length, np.float32)
    start = end - len(speech)
    audio[start:end] = speech
    level = float(np.sqrt(np.mean(speech**2)))
    before = start - int(rng.uniform(0.05, 0.6) * augment.RATE)
    if before > 0 and kind != "quiet" and rng.random() < 0.35:
        audio[:before] = _match(_talker(before, rng), level, rng)
    after = end + int(rng.uniform(0.02, 0.15) * augment.RATE)
    if after < length and kind != "quiet" and rng.random() < 0.35:
        audio[after:] = _match(_talker(length - after, rng), level, rng)
    audio = augment.scene(audio, _noise(rng), rng, clean=1 if kind == "quiet" else 0.15)
    return _state["features"](to_pcm(audio), WARMUP)


def _match(other: np.ndarray, level: float, rng) -> np.ndarray:
    own = max(float(np.sqrt(np.mean(other**2))), 1e-4)
    return other * level / own * rng.uniform(0.4, 1.2)


def _real(job) -> np.ndarray:
    """A whole recording of real speech, either untouched or in a made-up scene."""
    path, seed, changed = job
    rng = np.random.default_rng(seed)
    audio = read_wav(path)
    if changed and rng.random() < 0.6:
        audio = augment.scene(augment.change_speaker(audio, rng), _noise(rng), rng)
    return _state["features"](to_pcm(audio), WARMUP)


def _sounds(job) -> np.ndarray:
    """Noise, music or chatter without the wake word, sometimes with silence in it."""
    seconds, seed = job
    rng = np.random.default_rng(seed)
    audio = _noise(rng)(int(seconds * augment.RATE))
    if rng.random() < 0.3:
        audio[: int(len(audio) * rng.uniform(0.1, 0.9))] = 0
    peak = 10 ** (-rng.uniform(0, 50) / 20)
    audio = augment.microphone(audio, rng)
    return _state["features"](to_pcm(audio * peak / max(np.abs(audio).max(), 1e-4)), WARMUP)


class Builder:
    """Runs the slow part, from audio to embeddings, on all processor cores."""

    def __init__(self, models: dict, talkers: list, progress):
        self.progress = progress
        self.pool = ProcessPoolExecutor(
            os.cpu_count() or 1, get_context("spawn"), _open, (models, talkers)
        )

    def close(self) -> None:
        self.pool.shutdown()

    def _run(self, work, jobs: list) -> list[np.ndarray]:
        done = self.progress(self.pool.map(work, jobs, chunksize=8), len(jobs))
        return list(done)

    def spoken(self, clips: list, frames: int, copies: int, seed: int, kind: str = "mixed") -> Windows:
        jobs = [
            (clip, frames, [seed, copy, index], kind)
            for copy in range(copies)
            for index, clip in enumerate(clips)
        ]
        return Windows.join(self._run(_spoken, jobs), frames)

    def real(self, paths: list, seed: int, changed: bool) -> list[np.ndarray]:
        """The same for every word, and slow, so the result is kept for the next one."""
        folder = cache_dir() / "features"
        folder.mkdir(parents=True, exist_ok=True)
        result = {}
        for group in sorted({path.parent for path in paths}):
            file = folder / f"{group.parts[-3]}-{group.name}-{seed}-v1.npz"
            if not file.exists():
                every = sorted(group.glob("*.wav"))
                parts = self._run(_real, [(path, [seed, i], changed) for i, path in enumerate(every)])
                partial = file.with_suffix(".part")
                with open(partial, "wb") as f:
                    np.savez(f, names=[path.name for path in every], sizes=[len(p) for p in parts],
                             embeddings=np.concatenate(parts).astype(np.float16))
                partial.replace(file)
            saved = np.load(file)
            splits = np.split(saved["embeddings"].astype(np.float32), np.cumsum(saved["sizes"])[:-1])
            result |= {group / name: part for name, part in zip(saved["names"].tolist(), splits)}
        return [result[path] for path in paths]

    def sounds(self, minutes: float, seed: int) -> list[np.ndarray]:
        return self._run(_sounds, [(10, [seed, i]) for i in range(int(minutes * 6))])
