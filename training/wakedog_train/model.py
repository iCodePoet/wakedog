"""The word model: training, choosing a threshold, and exporting to ONNX."""

from pathlib import Path

import numpy as np
import torch
from torch import nn

from .data import Windows
from .features import CHUNK, EMBEDDING

COOLDOWN = 25  # chunks, the 2 seconds in spec/README.md
MAX_FALSE_PER_HOUR = 0.5


class WordModel(nn.Module):
    def __init__(self, frames: int, mean: torch.Tensor, std: torch.Tensor, width: int = 96):
        super().__init__()
        self.register_buffer("mean", mean)
        self.register_buffer("std", std)
        self.net = nn.Sequential(
            nn.Flatten(), nn.Dropout(0.2),
            nn.Linear(frames * EMBEDDING, width), nn.LayerNorm(width), nn.ReLU(), nn.Dropout(0.2),
            nn.Linear(width, width), nn.LayerNorm(width), nn.ReLU(),
            nn.Linear(width, 1),
        )

    def forward(self, x):
        return self.net((x - self.mean) / self.std)


class Panel(nn.Module):
    """Several models that vote. Each makes different mistakes, so together they make fewer."""

    def __init__(self, members: list[WordModel]):
        super().__init__()
        self.members = nn.ModuleList(members)

    def forward(self, x):
        return torch.stack([member(x) for member in self.members]).mean(0)


class _Export(nn.Module):
    def __init__(self, model):
        super().__init__()
        self.model = model

    def forward(self, x):
        return torch.sigmoid(self.model(x))


def gather(windows: Windows, picks: np.ndarray, frames: int) -> torch.Tensor:
    ends = windows.ends[picks]
    return torch.from_numpy(windows.embeddings[ends[:, None] + np.arange(1 - frames, 1)])


@torch.no_grad()
def predict(model: nn.Module, windows: Windows, frames: int) -> np.ndarray:
    model.eval()
    parts = np.array_split(np.arange(len(windows.ends)), max(1, len(windows.ends) // 4096))
    return np.concatenate([torch.sigmoid(model(gather(windows, p, frames)))[:, 0].numpy() for p in parts])


def best_per_clip(windows: Windows, scores: np.ndarray) -> np.ndarray:
    best = np.zeros(windows.clips.max() + 1, np.float32)
    np.maximum.at(best, windows.clips, scores)
    return best


def false_alarms(windows: Windows, scores: np.ndarray, threshold: float) -> int:
    """Detections as the app counts them: after one, the word is ignored for two seconds."""
    count, last_end, last_clip = 0, -COOLDOWN, -1
    for i in np.flatnonzero(scores >= threshold):
        if windows.clips[i] != last_clip or windows.ends[i] - last_end >= COOLDOWN:
            count += 1
            last_end, last_clip = windows.ends[i], windows.clips[i]
    return count


THRESHOLDS = np.round(np.arange(0.5, 0.96, 0.05), 2)


def pick_threshold(negative: Windows, scores: np.ndarray) -> float:
    """The lowest threshold with few enough false alarms."""
    # The recordings last only an hour or two, so one false alarm says little and is let through.
    allowed = max(1, int(MAX_FALSE_PER_HOUR * negative.seconds / 3600))
    for threshold in THRESHOLDS:
        if false_alarms(negative, scores, threshold) <= allowed:
            break
    return float(threshold)


def train(positive: Windows, similar: Windows, cut: Windows, real: Windows, frames: int, steps: int,
          seed: int, members: int = 3) -> Panel:
    trained = []
    for index in range(members):
        print(f"  model {index + 1}/{members}", flush=True)
        trained.append(_train_one(positive, similar, cut, real, frames, steps, seed + index))
    return Panel(trained).eval()


def _train_one(positive: Windows, similar: Windows, cut: Windows, real: Windows, frames: int, steps: int,
               seed: int) -> WordModel:
    torch.manual_seed(seed)
    rng = np.random.default_rng(seed)
    sample = torch.from_numpy(real.embeddings[rng.integers(len(real.embeddings), size=20_000)])
    model = WordModel(frames, sample.mean(0), sample.std(0) + 1e-3)
    optimizer = torch.optim.AdamW(model.parameters(), lr=1e-3, weight_decay=0.01)
    schedule = torch.optim.lr_scheduler.OneCycleLR(optimizer, 1e-3, total_steps=steps, pct_start=0.15)
    hard = np.arange(len(real.ends))
    for step in range(1, steps + 1):
        model.train()
        parts = [
            gather(windows, rng.integers(len(windows.ends), size=size), frames)
            for windows, size in ((positive, 256), (similar, 192), (cut, 64), (real, 512))
        ]
        x = torch.cat([*parts, gather(real, rng.choice(hard, 256), frames)])
        y = torch.zeros(len(x), 1)
        y[:256] = 1
        # Missing a word is a small annoyance and a false alarm a big one, so the penalty for
        # false alarms grows once the model knows the word.
        weight = torch.ones(len(x), 1)
        weight[256:] = 1 + 9 * step / steps
        loss = nn.functional.binary_cross_entropy_with_logits(model(x), y, weight)
        optimizer.zero_grad()
        loss.backward()
        optimizer.step()
        schedule.step()
        if step % max(1, steps // 6) == 0 and step < steps:
            # Keep practicing on the real sounds that the model confuses most with the word.
            hard = np.argsort(predict(model, real, frames))[-max(256, len(real.ends) // 200) :]
    return model.eval()


def export(model: nn.Module, frames: int, path: Path) -> None:
    import onnx

    example = torch.zeros(1, frames, EMBEDDING)
    torch.onnx.export(
        _Export(model).eval(), (example,), str(path), dynamo=False, opset_version=17,
        input_names=["embeddings"], output_names=["score"],
    )
    onnx.checker.check_model(onnx.load(str(path)))


def window_frames(longest_seconds: float) -> int:
    """How many embeddings it takes to see a whole word of this length, and at least the usual 16."""
    chunk = CHUNK / 16_000
    return int(np.clip(np.ceil((longest_seconds + 0.24 - 0.76) / chunk) + 1, 16, 48))
