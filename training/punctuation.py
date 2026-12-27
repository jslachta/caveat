"""Punctuation variants of a sentence.

Manipulative training sentences end with an exclamation mark more often than others. Without a counterweight the model
learns the mark instead of the words, so every sentence is trained on once more with other final punctuation or quotes.
"""

import random

from common import SEED

ENDINGS = (".", "!", "?", "")
QUOTES = (("", ""), ("„", "“"), ('"', '"'))
OPENING = "„“”\"'‚‘’«»"
CLOSING = "“”\"'‘’«»"
FINAL = ".!?…"


def core(text: str) -> str:
    """The sentence without outer quotes and final punctuation."""
    text = text.strip().rstrip(FINAL).rstrip()
    if len(text) > 1 and text[0] in OPENING and text[-1] in CLOSING:
        text = text[1:-1].strip()
    return text.rstrip(FINAL).rstrip()


def training_variant(sentence_id: str, text: str) -> str:
    """One variant that differs from the original; the same one every time, chosen by the sentence id."""
    rng = random.Random(f"{SEED}-augment-{sentence_id}")
    variants = [f"{start}{core(text)}{ending}{end}" for start, end in QUOTES for ending in ENDINGS]
    return rng.choice([v for v in variants if v != text.strip()])
