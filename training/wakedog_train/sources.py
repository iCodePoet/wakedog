"""Downloads and reads everything training needs: base models, the voice, and real speech."""

import csv
import hashlib
import json
import os
import re
import tarfile
import unicodedata
import urllib.request
from dataclasses import dataclass
from pathlib import Path

import numpy as np
import soundfile as sf

REPO = Path(__file__).resolve().parents[2]
CATALOG = REPO / "spec" / "catalog.json"

TTS_NAME = "sherpa-onnx-supertonic-3-tts-int8-2026-05-11"
TTS_URL = f"https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/{TTS_NAME}.tar.bz2"
TTS_SHA256 = "82fa96f91c4ef8abaae3a14a3f4153facf88bed821d1f7331cec2700f432c427"

NOISE_URL = "https://storage.googleapis.com/download.tensorflow.org/data/speech_commands_test_set_v0.02.tar.gz"
NOISE_SHA256 = "cc2a00c1147c2254e9be3fa0f779d8c17421dc349b86366567a8edfa9acd51df"

FLEURS_URL = "https://storage.googleapis.com/xtreme_translations/FLEURS102/{}.tar.gz"
# The voice speaks these languages, and FLEURS has real speech in all of them.
FLEURS_LOCALES = {
    "ar": "ar_eg", "bg": "bg_bg", "cs": "cs_cz", "da": "da_dk", "de": "de_de", "el": "el_gr",
    "en": "en_us", "es": "es_419", "et": "et_ee", "fi": "fi_fi", "fr": "fr_fr", "hi": "hi_in",
    "hr": "hr_hr", "hu": "hu_hu", "id": "id_id", "it": "it_it", "ja": "ja_jp", "ko": "ko_kr",
    "lt": "lt_lt", "lv": "lv_lv", "nl": "nl_nl", "pl": "pl_pl", "pt": "pt_br", "ro": "ro_ro",
    "ru": "ru_ru", "sk": "sk_sk", "sl": "sl_si", "sv": "sv_se", "tr": "tr_tr", "uk": "uk_ua",
    "vi": "vi_vn",
}


def cache_dir() -> Path:
    return Path(os.environ.get("WAKEDOG_CACHE", Path.home() / ".cache" / "wakedog"))


def sha256(path: Path) -> str:
    with open(path, "rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def download(url: str, path: Path, digest: str) -> Path:
    """Downloads [url] to [path] unless a file with the right SHA-256 is already there."""
    if path.exists() and sha256(path) == digest:
        return path
    print(f"  downloading {url}", flush=True)
    path.parent.mkdir(parents=True, exist_ok=True)
    partial = path.with_name(path.name + ".part")
    urllib.request.urlretrieve(url, partial)
    if sha256(partial) != digest:
        partial.unlink()
        raise RuntimeError(f"the downloaded file is not the expected one: {url}")
    partial.replace(path)
    return path


def base_models() -> dict[str, Path]:
    """The shared melspectrogram and embedding models, from the same catalog the app uses."""
    common = json.loads(CATALOG.read_text(encoding="utf-8"))["common"]
    return {
        f["role"]: download(f["file"]["url"], cache_dir() / "models" / f["file"]["name"], f["file"]["sha256"])
        for f in common["files"]
    }


def tts_dir() -> Path:
    folder = cache_dir() / "tts"
    target = folder / TTS_NAME
    if not (target / ".complete").exists():
        archive = download(TTS_URL, folder / f"{TTS_NAME}.tar.bz2", TTS_SHA256)
        with tarfile.open(archive) as tar:
            tar.extractall(folder, filter="data")
        (target / ".complete").touch()
        archive.unlink()
    return target


def noise_clips() -> list[np.ndarray]:
    """Real background noise: the one-second "silence" clips of the Speech Commands test set."""
    folder = cache_dir() / "noise"
    if not (folder / ".complete").exists():
        archive = download(NOISE_URL, cache_dir() / "speech_commands_test_set.tar.gz", NOISE_SHA256)
        folder.mkdir(parents=True, exist_ok=True)
        with tarfile.open(archive) as tar:
            for member in tar:
                if "_silence_" in member.name and member.name.endswith(".wav"):
                    (folder / Path(member.name).name).write_bytes(tar.extractfile(member).read())
        (folder / ".complete").touch()
        archive.unlink()
    return [read_wav(p) for p in sorted(folder.glob("*.wav"))]


@dataclass(frozen=True)
class Utterance:
    path: Path
    text: str


def fleurs(language: str) -> dict[str, list[Utterance]]:
    """Real people reading sentences aloud, as {"train" | "dev" | "test": utterances}."""
    locale = FLEURS_LOCALES[language]
    root = cache_dir() / "fleurs"
    folder = root / locale
    if not (folder / ".complete").exists():
        url = FLEURS_URL.format(locale)
        print(f"  downloading about 2 GB: {url}", flush=True)
        root.mkdir(parents=True, exist_ok=True)
        # Unpacked while it downloads, so the archive never takes up disk space.
        with urllib.request.urlopen(url) as response, tarfile.open(fileobj=response, mode="r|gz") as tar:
            tar.extractall(root, filter="data")
        (folder / ".complete").touch()
    splits = {}
    for split in ("train", "dev", "test"):
        with open(folder / f"{split}.tsv", encoding="utf-8", newline="") as f:
            rows = list(csv.reader(f, delimiter="\t", quoting=csv.QUOTE_NONE))
        found = [Utterance(folder / "audio" / split / row[1], row[3]) for row in rows]
        splits[split] = [u for u in found if u.path.exists()]
    return splits


def read_wav(path) -> np.ndarray:
    """Reads any audio file as 16 kHz mono floats from -1 to 1."""
    audio, rate = sf.read(path, dtype="float32", always_2d=True)
    return resample(audio.mean(axis=1), rate, 16_000)


def resample(audio: np.ndarray, source: int, target: int) -> np.ndarray:
    if source == target:
        return audio
    from math import gcd

    from scipy.signal import resample_poly

    divisor = gcd(source, target)
    return resample_poly(audio, target // divisor, source // divisor).astype(np.float32)


def normalize_text(text: str) -> str:
    """Letters and digits only, so that "Hey, Claude!" and "hey claude" compare equal."""
    return re.sub(r"[\W_]+", "", unicodedata.normalize("NFC", text).casefold())
