"""Fast checks that need the two shared models but no voice and no data sets."""

import json
import sys
from pathlib import Path
from types import SimpleNamespace

import numpy as np
import pytest
import soundfile as sf

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from wakedog_train import augment, cli, data, features, model, phrases, sources, voices

TESTDATA = sources.REPO / "spec" / "testdata"
CATALOG = TESTDATA.parent / "catalog.json"


@pytest.fixture(scope="session")
def base_models():
    return sources.base_models()


def test_matches_the_reference_scores(base_models):
    """The same check that spec/README.md asks of every implementation."""
    golden = json.loads((TESTDATA / "golden_scores.json").read_text())
    catalog = json.loads(CATALOG.read_text(encoding="utf-8"))
    word = next(w["file"] for w in catalog["words"] if w["file"]["name"] == golden["model"])
    path = sources.download(word["url"], sources.cache_dir() / "models" / word["name"], word["sha256"])
    opened, extract = features.session(path), features.Features(base_models)
    for name, expected in golden["scores"].items():
        pcm, rate = sf.read(TESTDATA / name, dtype="int16")
        assert rate == 16_000
        scores = features.score(opened, extract(pcm))
        assert len(scores) == len(expected)
        assert np.abs(scores - expected).max() < 0.001


def test_skipping_the_start_does_not_change_the_rest(base_models):
    extract = features.Features(base_models)
    pcm, _ = sf.read(TESTDATA / "hey_jarvis_synth.wav", dtype="int16")
    np.testing.assert_allclose(extract(pcm)[9:], extract(pcm, 9), atol=1e-4)


@pytest.mark.parametrize("phrase", ["hey claude", "헤이 클로드", "marvin"])
def test_lookalikes_never_contain_the_word(phrase):
    rng = np.random.default_rng(0)
    vocabulary = ["table", "사과", "클로드", "marvin", "hey", "claude"]
    found = phrases.lookalikes(phrase, vocabulary, 500, rng)
    assert len(found) == 500
    target = sources.normalize_text(phrase)
    assert not [text for text in found if target in sources.normalize_text(text)]


def test_word_list_handles_punctuation_and_unspaced_writing():
    assert phrases.word_list(['the "cloud", in 1999', "the cloud"]) == ["cloud", "in", "the"]
    assert "これは日" in phrases.word_list(["これは日本語で書かれた文章です。"])


def test_nearest_finds_similar_words():
    assert phrases.nearest("marvin", ["table", "marble", "marvin", "cloud"], 1) == ["marble"]
    assert phrases.nearest("클로드", ["사과", "클라우드", "나무"], 1) == ["클라우드"]


def test_hangul_mutation_changes_two_syllables():
    rng = np.random.default_rng(0)
    for _ in range(200):
        changed = phrases.mutate("클로드", rng)
        assert len(changed) == 3 and sum(a != b for a, b in zip(changed, "클로드")) == 2
        assert all("가" <= c <= "힣" for c in changed)


def test_training_voices_never_use_the_held_out_presets(tmp_path):
    header = np.array([10, 50, 256, 10, 8, 16], "<i8").tobytes()
    presets = np.zeros(10, "<f4")
    presets[list(voices.HELD_OUT)] = 1  # so a voice's value is its share of held-out presets
    body = np.repeat(presets, voices.STYLE).tobytes() + np.repeat(presets, voices.DURATION).tobytes()
    (tmp_path / "in.bin").write_bytes(header + body)
    for held_out in (False, True):
        voices.make_voices(tmp_path / "in.bin", tmp_path / "out.bin", 40, held_out, np.random.default_rng(0))
        raw = (tmp_path / "out.bin").read_bytes()
        assert np.frombuffer(raw[:48], "<i8").tolist() == [40, 50, 256, 40, 8, 16]
        values = np.frombuffer(raw[48:], "<f4")
        assert len(values) == 40 * (voices.STYLE + voices.DURATION)
        assert (values >= 0.69).all() if held_out else (np.abs(values) < 1e-6).all()


def test_trim_keeps_only_the_sound():
    tone = np.sin(np.arange(8000) / 5).astype(np.float32) * 0.3
    trimmed = voices.trim(np.concatenate([np.zeros(5000, np.float32), tone, np.zeros(9000, np.float32)]))
    assert abs(len(trimmed) - 8000) <= 320


def test_spoken_word_fills_the_model_input(base_models):
    data._state.update(
        features=features.Features(base_models), noises=[np.random.default_rng(0).standard_normal(16_000)],
        talkers=[np.random.default_rng(1).standard_normal(40_000).astype(np.float32) * 0.1],
    )
    speech = np.sin(np.arange(12_000) / 9).astype(np.float32) * 0.2
    for seed in range(12):
        kind = ["mixed", "quiet", "cut"][seed % 3]
        assert data._spoken((speech, 16, [seed], kind)).shape == (16 + data.ENDINGS - 1, 96)


def test_sounds_are_finite():
    rng = np.random.default_rng(0)
    for _ in range(40):
        sound = augment.background(16_000, [np.ones(16_000)], lambda n: rng.standard_normal(n), rng)
        out = augment.scene(sound * 0.1, lambda n: rng.standard_normal(n), rng)
        assert np.isfinite(out).all() and np.abs(out).max() <= 1


def test_false_alarms_respect_the_pause_and_recording_borders():
    parts = [np.zeros((60, 96), np.float32), np.zeros((60, 96), np.float32)]
    windows = data.Windows.join(parts, 16)
    scores = np.zeros(len(windows.ends))
    scores[[0, 5, 24, 25, 44, 45]] = 1  # the second recording starts at position 45
    assert model.false_alarms(windows, scores, 0.5) == 3


def test_training_and_export(tmp_path):
    """Learns an easy made-up difference, and exports a model that follows spec/README.md."""
    rng = np.random.default_rng(0)

    def windows(count, shift):
        return data.Windows.join([rng.standard_normal((18, 96)).astype(np.float32) + shift for _ in range(count)], 16)

    trained = model.train(windows(100, 1), windows(100, 0), windows(100, 0), windows(300, 0), 16, 100, 0, 2)
    held, quiet = windows(30, 1), windows(30, 0)
    threshold = model.pick_threshold(quiet, model.predict(trained, quiet, 16))
    assert (model.best_per_clip(held, model.predict(trained, held, 16)) >= threshold).mean() > 0.9
    path = tmp_path / "test_word.onnx"
    model.export(trained, 16, path)
    cli.verify_export(path, trained, held, 16)
    written = cli.manifest("test_word", SimpleNamespace(phrase="test word", language="en", contributor="octocat"), path, threshold)
    assert written["contributor"] == "octocat"
    assert written["file"]["sha256"] == sources.sha256(path)
    assert written["pipeline"] == json.loads(CATALOG.read_text(encoding="utf-8"))["words"][0]["pipeline"]


def test_longer_words_get_a_longer_input():
    assert model.window_frames(0.5) == 16
    assert model.window_frames(2.5) > 16


def test_korean_words_need_an_id(monkeypatch, capsys):
    monkeypatch.setattr(sys, "argv", ["wakedog_train", "헤이 클로드", "--language", "ko"])
    with pytest.raises(SystemExit):
        cli.main()
    assert "--id" in capsys.readouterr().err
