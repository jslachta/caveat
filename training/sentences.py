"""Sentence splitting for Czech and English, used only to prepare training sentences.

The app gets its own splitter in Caveat.Core; the two should agree on the rules below:
a sentence ends at . ! ? or … (also repeated, also followed by a closing quote or bracket)
when whitespace and an uppercase letter, digit or opening quote follow, unless the dot
belongs to a known abbreviation, a single initial or an ordinal number before a lowercase word.
"""

import re

ABBREVIATIONS = {
    "cs": {
        "např", "tzv", "tj", "tzn", "mj", "apod", "atd", "aj", "resp", "popř", "příp", "cca", "č", "čl", "odst",
        "písm", "str", "s", "r", "sv", "tis", "mil", "mld", "kč", "hod", "min", "p", "pí", "pan", "ing", "mgr",
        "mudr", "judr", "phdr", "rndr", "doc", "prof", "dr", "bc", "ph", "csc", "st", "ml", "vs", "srov", "viz",
        "zák", "sb", "ust", "bod", "obr", "tab", "roč", "ul", "nám", "tel", "max", "min", "zn", "pozn", "angl",
    },
    "en": {
        "mr", "mrs", "ms", "dr", "prof", "sr", "jr", "st", "vs", "etc", "e.g", "i.e", "no", "nos", "vol", "fig",
        "inc", "ltd", "co", "corp", "gen", "col", "lt", "sgt", "capt", "rev", "hon", "rt", "gov", "sen", "rep",
        "jan", "feb", "mar", "apr", "jun", "jul", "aug", "sep", "sept", "oct", "nov", "dec", "a.m", "p.m", "u.s",
        "u.k", "approx", "dept", "est", "min", "max", "mt", "ph", "cf", "p", "pp", "para", "art", "sec",
    },
}

_BOUNDARY = re.compile(r"([.!?…]+[\"'“”’)\]]*)(\s+)(?=[\"'„“‘(\[]?[A-ZÁČĎÉĚÍŇÓŘŠŤÚŮÝŽ0-9])")
_LAST_WORD = re.compile(r"([\w.]+)$", re.UNICODE)


def split_sentences(text: str, lang: str) -> list[str]:
    text = re.sub(r"\s+", " ", text).strip()
    if not text:
        return []
    abbreviations = ABBREVIATIONS.get(lang, set())
    sentences: list[str] = []
    start = 0
    for match in _BOUNDARY.finditer(text):
        end = match.end(1)
        mark = match.group(1)
        if mark.startswith("."):
            before = _LAST_WORD.search(text[start:match.start(1)])
            word = before.group(1) if before else ""
            following = text[match.end():match.end() + 1]
            if word.lower().rstrip(".") in abbreviations or word.lower() in abbreviations:
                continue
            if len(word) == 1 and word.isalpha() and word.isupper():
                continue  # initial: "J. Novák"
            if lang == "cs" and word.isdigit() and not following.isupper():
                continue  # ordinal: "14. listopadu", "1. máj"
        sentences.append(text[start:end].strip())
        start = match.end()
    tail = text[start:].strip()
    if tail:
        sentences.append(tail)
    return sentences


def word_count(sentence: str) -> int:
    return len(sentence.split())
