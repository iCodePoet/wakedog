"""Makes clean recordings sound like a phone hearing someone across a room."""

import numpy as np
from scipy.signal import butter, fftconvolve, resample_poly, sosfilt

RATE = 16_000


def colored_noise(length: int, rng) -> np.ndarray:
    """Steady noise, from a hiss (white) to a rumble (brown)."""
    spectrum = np.fft.rfft(rng.standard_normal(length))
    shape = np.arange(1, len(spectrum) + 1) ** -rng.uniform(0, 1.2)
    return _unit(np.fft.irfft(spectrum * shape, length))


def melody(length: int, rng) -> np.ndarray:
    """Simple made-up music, since the free data sets used here have no real music."""
    out = np.zeros(length, np.float32)
    at = 0
    while at < length:
        size = min(length - at, int(rng.uniform(0.12, 0.6) * RATE))
        time = np.arange(size) / RATE
        for _ in range(rng.integers(1, 4)):
            pitch = 110 * 2 ** (rng.integers(0, 36) / 12)
            for harmonic in range(1, 6):
                if pitch * harmonic < RATE / 2:
                    tone = np.sin(2 * np.pi * pitch * harmonic * time + rng.uniform(0, 6))
                    out[at : at + size] += tone * np.exp(-time * rng.uniform(1, 6)) / harmonic
        if rng.random() < 0.5:
            hit = rng.standard_normal(size) * np.exp(-time * 40)
            out[at : at + size] += hit
        at += size
    return _unit(out)


def _unit(audio: np.ndarray) -> np.ndarray:
    return (audio / max(float(np.sqrt(np.mean(audio**2))), 1e-6)).astype(np.float32)


def fit(audio: np.ndarray, length: int, rng) -> np.ndarray:
    """A random stretch of [audio], repeated if it is too short."""
    if len(audio) < length:
        audio = np.tile(audio, length // max(len(audio), 1) + 1)
    start = int(rng.integers(len(audio) - length + 1))
    return audio[start : start + length]


def background(length: int, noises: list, talkers, rng) -> np.ndarray:
    """Noise at a level of 1. [talkers] returns a random stretch of someone speaking."""
    kind = rng.random()
    if kind < 0.3:
        return colored_noise(length, rng)
    if kind < 0.6:
        return _unit(fit(noises[rng.integers(len(noises))], length, rng))
    if kind < 0.75:
        return melody(length, rng)
    crowd = sum(_unit(talkers(length)) for _ in range(int(rng.integers(1, 6))))
    return _unit(crowd)


def room(audio: np.ndarray, rng) -> np.ndarray:
    """Adds the echo of a made-up room, without moving the end of the speech."""
    decay = rng.uniform(0.08, 0.6)
    size = int(decay * RATE)
    time = np.arange(size) / RATE
    echo = rng.standard_normal(size) * 10 ** (-3 * time / decay)
    echo[: int(rng.uniform(0.001, 0.008) * RATE)] = 0
    echo *= 10 ** (-rng.uniform(0, 15) / 20) / max(np.sqrt(np.sum(echo**2)), 1e-6)
    echo[0] = 1
    return fftconvolve(audio, echo)[: len(audio)].astype(np.float32)


def microphone(audio: np.ndarray, rng) -> np.ndarray:
    """Gently emphasizes some pitches over others, as different microphones do."""
    low, high = np.exp(rng.uniform(np.log(80), np.log(6000), 2)) * [0.8, 1.25]
    low, high = sorted((low, min(high, 7500)))
    if high - low > 100:
        band = sosfilt(butter(1, [low, high], "bandpass", fs=RATE, output="sos"), audio)
        audio = audio + band * rng.uniform(-0.6, 1.2)
    if rng.random() < 0.3:
        audio = sosfilt(butter(2, rng.uniform(100, 350), "highpass", fs=RATE, output="sos"), audio)
    if rng.random() < 0.3:
        audio = sosfilt(butter(2, rng.uniform(3000, 7000), "lowpass", fs=RATE, output="sos"), audio)
    return audio.astype(np.float32)


def change_speaker(audio: np.ndarray, rng) -> np.ndarray:
    """Plays speech slightly slower or faster, which also makes the speaker sound bigger or smaller."""
    return resample_poly(audio, 100, int(rng.integers(85, 119))).astype(np.float32)


def scene(speech: np.ndarray, noise, rng, clean: float = 0.15) -> np.ndarray:
    """Room, microphone, noise and volume for [speech]. [noise] returns a level-1 background."""
    if rng.random() < 0.6:
        speech = room(speech, rng)
    active = speech[np.abs(speech) > 1e-3]
    level = float(np.sqrt(np.mean(active**2))) if len(active) else 0.05
    if rng.random() >= clean:
        speech = speech + noise(len(speech)) * level * 10 ** (-rng.uniform(0, 25) / 20)
    speech = microphone(speech, rng)
    peak = 10 ** (-rng.uniform(1, 32) / 20)
    return speech * peak / max(float(np.abs(speech).max()), 1e-4)
