"""Turns audio into embeddings exactly as the app does. The steps are described in spec/README.md."""

import numpy as np
import onnxruntime as ort

CHUNK = 1280
CONTEXT = 480
MEL_FRAMES = 76
MEL_BINS = 32
EMBEDDING = 96
# The embeddings before this one still contain some of the made-up start of the buffer.
WARMUP = 9


def session(path, threads: int = 1) -> ort.InferenceSession:
    options = ort.SessionOptions()
    options.intra_op_num_threads = threads
    options.inter_op_num_threads = 1
    options.log_severity_level = 3
    return ort.InferenceSession(str(path), options, providers=["CPUExecutionProvider"])


class Features:
    def __init__(self, models: dict, threads: int = 1):
        self.mel = session(models["melspectrogram"], threads)
        self.embedding = session(models["embedding"], threads)
        self.mel_input = self.mel.get_inputs()[0].name
        self.embedding_input = self.embedding.get_inputs()[0].name

    def __call__(self, pcm: np.ndarray, start: int = 0) -> np.ndarray:
        """Returns one embedding for each whole 80 ms chunk of 16-bit [pcm] from chunk [start] on."""
        count = len(pcm) // CHUNK
        if count <= start:
            return np.zeros((0, EMBEDDING), np.float32)
        samples = pcm[: count * CHUNK].astype(np.float32)
        rows = [np.ones((MEL_FRAMES, MEL_BINS), np.float32)]
        # One call per chunk: the model limits its range by the loudest sound in the call, so
        # handing it a whole recording at once gives different values than the app sees.
        for i in range(count):
            piece = samples[max(0, i * CHUNK - CONTEXT) : (i + 1) * CHUNK]
            out = self.mel.run(None, {self.mel_input: piece[None]})[0]
            rows.append(out.reshape(-1, MEL_BINS) / 10 + 2)
        mel = np.concatenate(rows)
        # The first chunk has no samples before it and gives 5 rows. Every other chunk gives 8.
        ends = MEL_FRAMES + 5 + 8 * np.arange(start, count)
        result = []
        for part in np.array_split(ends, max(1, len(ends) // 64)):
            windows = np.stack([mel[end - MEL_FRAMES : end] for end in part])[..., None]
            result.append(self.embedding.run(None, {self.embedding_input: windows})[0])
        return np.concatenate(result).reshape(-1, EMBEDDING)


def to_pcm(audio: np.ndarray) -> np.ndarray:
    return (np.clip(audio, -1, 1) * 32767).astype(np.int16)


def score(model: ort.InferenceSession, embeddings: np.ndarray) -> np.ndarray:
    """One score per embedding. It is 0 until the model's input is full, as in the app."""
    entry = model.get_inputs()[0]
    frames = entry.shape[1]
    scores = np.zeros(len(embeddings), np.float32)
    for i in range(frames - 1, len(embeddings)):
        window = embeddings[i - frames + 1 : i + 1][None]
        scores[i] = model.run(None, {entry.name: window})[0].item()
    return scores
