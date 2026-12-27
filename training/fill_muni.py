"""Adds the sentence texts to data/muni/labels.jsonl from your own copy of the MUNI corpus.

The corpus (MU-NLPC/Propaganda, CC BY-NC-SA 4.0) is not redistributed here, only our labels are.
Get it from https://huggingface.co/datasets/MU-NLPC/Propaganda, revision
cde669cb34a89724f14ac3fe8ad476eb79f70390, and pass the directory with the two .parquet files.

Usage:  python fill_muni.py <directory with *.parquet>
Needs:  pyarrow
Output: data/muni/sentences.jsonl (git-ignored; it falls under the licence of the corpus)
"""

import hashlib
import json
import random
import sys
from pathlib import Path

import pyarrow.parquet as pq

from sentences import split_sentences, word_count

MUNI = Path(__file__).resolve().parent / "data" / "muni"
# Of the ids and texts of all labeled sentences. The ids are positions in a seeded selection,
# so another corpus version or another sentence splitter would silently attach labels to wrong sentences.
EXPECTED_SHA256 = "18d40ccf02ada1c90f022ba8f40b3e0e69e32a103e40f2f376f5ca3aeed8d59a"
SEED = 20261115
TECHNIQUES = ("labeling", "fear-mongering")
UNMARKED_PER_ARTICLE = 2
MIN_WORDS, MAX_WORDS = 5, 60


def sentences_with_offsets(text: str):
    """Yields (start, end, sentence); the rest of a paragraph is skipped once a sentence cannot be located."""
    position = 0
    for paragraph in text.split("\n"):
        cursor = 0
        for sentence in split_sentences(paragraph, "cs"):
            found = paragraph.find(sentence, cursor)
            if found < 0:
                break
            yield position + found, position + found + len(sentence), sentence
            cursor = found + len(sentence)
        position += len(paragraph) + 1


def is_marked(start: int, end: int, passages: list[dict]) -> bool:
    """The sentence shares at least half of the shorter one of the two with a passage marked in the corpus."""
    return any(
        (min(end, p["end"]) - max(start, p["start"])) * 2 >= min(end - start, p["end"] - p["start"]) for p in passages
    )


def select(directory: Path):
    """The same selection the labels were made on: every marked sentence and two others per article."""
    rng = random.Random(SEED)
    for path in sorted(directory.glob("*.parquet")):
        for article in pq.read_table(path).to_pylist():
            passages = [r for r in article["ranges"] or [] if r["attribute"] in TECHNIQUES]
            marked, plain = [], []
            for start, end, sentence in sentences_with_offsets(article["text"]):
                if MIN_WORDS <= word_count(sentence) <= MAX_WORDS:
                    (marked if is_marked(start, end, passages) else plain).append((sentence, article["id"]))
            rng.shuffle(plain)
            yield from marked + plain[:UNMARKED_PER_ARTICLE]


def main() -> None:
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    if not any(Path(sys.argv[1]).glob("*.parquet")):
        raise SystemExit(f"There are no .parquet files in {sys.argv[1]}.")
    corpus = {f"muni-{i:06d}": row for i, row in enumerate(select(Path(sys.argv[1])))}
    rows = [json.loads(line) for line in (MUNI / "labels.jsonl").open(encoding="utf-8")]
    if any(r["id"] not in corpus for r in rows):
        raise SystemExit("Some labeled sentences are not in this copy of the corpus. Is it the revision named above?")
    for row in rows:
        row["text"], row["group"] = corpus[row["id"]]
        row["lang"], row["source"] = "cs", "muni"
    digest = hashlib.sha256("\n".join(f"{r['id']}\t{r['text']}" for r in rows).encode()).hexdigest()
    if digest != EXPECTED_SHA256:
        raise SystemExit("The texts differ from those that were labeled. Is it the revision named above?")
    out = MUNI / "sentences.jsonl"
    out.write_text("".join(json.dumps(r, ensure_ascii=False) + "\n" for r in rows), encoding="utf-8", newline="\n")
    print(f"{len(rows)} sentences written to {out}")


if __name__ == "__main__":
    main()
