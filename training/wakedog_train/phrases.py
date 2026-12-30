"""Texts for the voice to read: ways to say the wake word, and phrases that only resemble it."""

import unicodedata
from difflib import SequenceMatcher

import numpy as np

from .sources import normalize_text

# Hangul syllables are built from three parts, whose order within Unicode is fixed.
HANGUL_FIRST = "ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎ"
HANGUL_VOWEL = "ㅏㅐㅑㅒㅓㅔㅕㅖㅗㅘㅙㅚㅛㅜㅝㅞㅟㅠㅡㅢㅣ"

# Sounds are swapped only across groups, since sounds within one are too close to tell apart.
FIRST_GROUPS = ["ㄱㄲㅋ", "ㄷㄸㅌ", "ㅂㅃㅍ", "ㅅㅆ", "ㅈㅉㅊ", "ㄴ", "ㄹ", "ㅁ", "ㅎ"]
VOWEL_GROUPS = ["ㅏㅑ", "ㅐㅔㅒㅖ", "ㅓㅕ", "ㅗㅛ", "ㅜㅠ", "ㅡ", "ㅣ"]
PUNCTUATION = ".,!?\"'()[]{}:;-–—…“”‘’«»„。、「」・¿¡"
LATIN_GROUPS = ["ckqg", "td", "pb", "szx", "vf", "m", "n", "l", "r", "h", "w", "j"]


def word_list(texts: list[str]) -> list[str]:
    """The different words in [texts]. Unspaced writing, such as Japanese, is cut into short pieces."""
    parts = " ".join(texts).split()
    if np.median([len(part) for part in parts]) > 12:
        parts = [part[i : i + 4] for part in parts for i in range(0, len(part), 4)]
    words = {part.strip(PUNCTUATION) for part in parts}
    return sorted(w for w in words if 1 < len(w) < 12 and not any(c.isdigit() for c in w))


def spoken_variants(phrase: str) -> list[str]:
    """Punctuation changes how the voice says a phrase, which gives more varied recordings."""
    words = phrase.split()
    variants = [phrase, f"{phrase}!", f"{phrase}?", f"{phrase}.", f"{phrase}~"]
    if len(words) > 1:
        variants += [f"{words[0]}, {' '.join(words[1:])}", f"{words[0]}, {' '.join(words[1:])}!"]
    return variants


def _swap(symbol: str, groups: list[str], rng) -> str | None:
    others = [group for group in groups if symbol not in group]
    if len(others) == len(groups):
        return None
    return str(rng.choice(list(others[rng.integers(len(others))])))


def _mutate_once(word: str, skip: set, rng) -> tuple[str, int] | None:
    for index in rng.permutation(len(word)):
        letter = word[index]
        if index in skip:
            continue
        code = ord(letter) - 0xAC00
        if 0 <= code < 11172:
            first, vowel, last = code // 588, code % 588 // 28, code % 28
            if rng.random() < 0.5 and (new := _swap(HANGUL_FIRST[first], FIRST_GROUPS, rng)):
                first = HANGUL_FIRST.index(new)
            elif new := _swap(HANGUL_VOWEL[vowel], VOWEL_GROUPS, rng):
                vowel = HANGUL_VOWEL.index(new)
            else:
                continue
            new_letter = chr(0xAC00 + first * 588 + vowel * 28 + last)
        else:
            new_letter = _swap(letter.lower(), LATIN_GROUPS, rng)
            if new_letter is None:
                continue
        return word[:index] + new_letter + word[index + 1 :], int(index)
    return None


def mutate(word: str, rng) -> str | None:
    """Changes two sounds of [word] to clearly different ones, or returns None if it can't.

    With only one changed, such as "narvin" for "marvin", even people mishear it, and training on
    those makes the model ignore the real word too.
    """
    word = unicodedata.normalize("NFC", word)
    changed = set()
    for _ in range(2):
        result = _mutate_once(word, changed, rng)
        if result is None:
            return None
        word, index = result
        changed.add(index)
    return word


def nearest(word: str, vocabulary: list[str], count: int) -> list[str]:
    """Real words that sound most like [word], judging by their letters: "marble" for "marvin"."""

    def letters(text: str) -> str:
        return unicodedata.normalize("NFKD", text.casefold())  # splits Hangul into its sounds

    matcher = SequenceMatcher(None, "", letters(word), autojunk=False)
    scores = []
    for other in vocabulary:
        matcher.set_seq1(letters(other))
        # The start of a word weighs more, since that is where confusion begins.
        start = SequenceMatcher(None, letters(other)[:4], letters(word)[:4], autojunk=False).ratio()
        scores.append(matcher.ratio() + start / 2)
    order = np.argsort(scores)[::-1]
    return [vocabulary[i] for i in order if vocabulary[i].casefold() != word.casefold()][:count]


def lookalikes(phrase: str, vocabulary: list[str], count: int, rng) -> list[str]:
    """Phrases that share some of the wake word but are not it: "hey", "hey table", "they cloud"."""
    words = phrase.split()
    target = normalize_text(phrase)
    near = [nearest(word, vocabulary, 40) for word in words]
    found = []
    while len(found) < count:
        kind = rng.random()
        changed = list(words)
        index = int(rng.integers(len(words)))
        if len(words) > 1 and kind < 0.2:
            changed = [words[index]]
        elif kind < 0.55:
            # All words at once: "they claude" would be too close to "hey claude" to tell apart.
            changed = [str(rng.choice(options)) for options in near]
        elif kind < 0.7:
            changed[index] = str(rng.choice(vocabulary))
        elif kind < 0.85:
            changed[index] = mutate(words[index], rng) or str(rng.choice(vocabulary))
        else:
            changed = [str(w) for w in rng.choice(vocabulary, int(rng.integers(1, 4)))]
        text = " ".join(changed)
        if target not in normalize_text(text):
            found.append(text)
    return found
