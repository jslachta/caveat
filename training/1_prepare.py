"""Step 1: turns the answers of the language model into training sentences and downloads the encoder.

Qwen3-14B was asked about every sentence and technique, first with Czech instructions and, unless the answer was a clear
no, again with English ones (0_label.py). A type is present if both answers are yes and absent if the first is no and
the second, if asked, is no too. Where they disagree, the sentence is left out for that type.

Techniques are rare. All sentences that were asked about twice are used, but of the rest only a random part; each of
those then stands for several sentences ("weight") when precision is measured.

Your own sentences go to data/extra/*.jsonl and are all used, see README.md.

Usage:  python 1_prepare.py [--smoke] [--encoder=<key>] [--without-muni]
        --without-muni  trains without the MUNI sentences, which you have to add yourself (fill_muni.py)
Output: work/<full|smoke>/sentences.jsonl, work/encoders/<key>/
"""

import json
import random
import sys
from collections import Counter

from huggingface_hub import hf_hub_download

from common import DATA, SEED, SMOKE, SMOKE_NOTE, WORK, chosen_encoder, type_ids

ENCODER_FILES = ("config.json", "model.safetensors", "tokenizer.json", "sentencepiece.bpe.model")
TOTAL = 12_000  # sentences to train on, without your own
SMOKE_POSITIVES_PER_TYPE, SMOKE_NEGATIVES = 12, 80


def read(name: str) -> list[dict]:
    return [json.loads(line) for line in (DATA / name).open(encoding="utf-8")]


def resolve(row: dict, types: list[str]) -> dict[str, bool | None]:
    """One label per type: True, False, or None = do not use the sentence for this type."""
    if "labels" in row:  # your own sentence
        return {t: row["labels"].get(t) for t in types}
    labels = {}
    for t in types:
        said = [p >= 0.5 for p in row["answers"][t]]
        labels[t] = said[0] if all(s == said[0] for s in said) else None
        if len(said) == 1 and said[0]:
            raise SystemExit(f"{row['id']}: a yes to {t} was not asked about again.")
    return labels


def read_extra(types: list[str]) -> list[dict]:
    rows = []
    for path in sorted((DATA / "extra").glob("*.jsonl")):
        for number, row in enumerate(read(f"extra/{path.name}"), start=1):
            wrong = set(row.get("labels", {})) - set(types)
            if not row.get("text", "").strip() or row.get("lang") not in ("cs", "en") or "labels" not in row or wrong:
                raise SystemExit(f"{path.name}, line {number}: needs text, lang (cs or en) and labels with types from "
                                 f"types.yaml. {'Unknown types: ' + ', '.join(sorted(wrong)) if wrong else ''}")
            name = f"extra-{path.stem}-{number:05d}"
            rows.append({"id": name, "source": "extra", "group": row.get("group", name), **{k: row[k] for k in ("text", "lang", "labels")}})
    return rows


def main() -> None:
    types = type_ids()
    rows = read("parlamint.jsonl")
    if not SMOKE and "--without-muni" not in sys.argv:
        if not (DATA / "muni" / "sentences.jsonl").exists():
            raise SystemExit("The MUNI sentences are missing. Add them with fill_muni.py, or pass --without-muni.")
        rows += read("muni/sentences.jsonl")
    rows.sort(key=lambda r: r["order"])
    extra = read_extra(types)
    known = {e["text"] for e in extra}  # your label replaces ours
    rows = [r for r in rows if r["text"] not in known]

    asked_twice, plain = [], []
    for r in rows:
        r["labels_final"] = resolve(r, types)
        (asked_twice if any(len(a) > 1 for a in r["answers"].values()) else plain).append(r)
    rng = random.Random(SEED)
    rng.shuffle(plain)
    rng.shuffle(asked_twice)
    asked_twice.sort(key=lambda r: not any(v is not False for v in r["labels_final"].values()))
    if SMOKE:
        picked = {r["id"]: r for t in types for r in [r for r in asked_twice if r["labels_final"][t]][:SMOKE_POSITIVES_PER_TYPE]}
        chosen, plain, weight = [(r, 1.0) for r in picked.values()], plain[:SMOKE_NEGATIVES], 1.0
    else:
        chosen, count = [(r, 1.0) for r in asked_twice], max(TOTAL - len(asked_twice), 1)
        weight, plain = max(len(plain) / count, 1.0), plain[:count]
    chosen += [(r, weight) for r in plain]
    rng.shuffle(chosen)
    chosen += [(r | {"labels_final": resolve(r, types)}, 1.0) for r in extra]

    sentences = [
        {"id": r["id"], "text": r["text"], "lang": r["lang"], "source": r["source"],
         "group": r["group"],  # the speech or article; one group is never split between training and testing
         "labels": r["labels_final"], "weight": round(w, 4)}
        for r, w in chosen
    ]
    WORK.mkdir(parents=True, exist_ok=True)
    with (WORK / "sentences.jsonl").open("w", encoding="utf-8", newline="\n") as out:
        out.writelines(json.dumps(s, ensure_ascii=False) + "\n" for s in sentences)
    print(f"{len(sentences)} sentences: {dict(Counter(s['source'] for s in sentences))}")
    for t in types:
        counts = Counter(s["labels"][t] for s in sentences)
        print(f"  {t:14} present {counts[True]:5}  absent {counts[False]:5}  not used {counts[None]:5}")

    encoder = chosen_encoder()
    for name in ENCODER_FILES:
        hf_hub_download(encoder.repo, name, revision=encoder.revision, local_dir=encoder.dir)
    print(f"encoder {encoder.repo} in {encoder.dir}")
    if SMOKE:
        print(SMOKE_NOTE)


if __name__ == "__main__":
    main()
