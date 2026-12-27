"""Computes results.json from scores and counts. Runs in about a minute and needs no texts of the MUNI corpus.

encoder_scores.tsv   scores of the model in the app from cross-validation (training/2_evaluate.py, 5_compare.py --save)
tfidf_scores.tsv, rules.tsv   simpler methods (1_baselines.py)
counts.json          counts from data that cannot be published; everything derived from them is computed here

Usage:  (in training/) uv run python ../benchmark/2_results.py
Output: benchmark/results.json
"""

import csv
import importlib
import json
import math
import sys
from pathlib import Path

import numpy as np
from sklearn.metrics import average_precision_score, precision_recall_curve

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "training"))
prepare = importlib.import_module("1_prepare")
soften = importlib.import_module("4_export").soften
from common import SEED, type_ids  # noqa: E402

SAMPLES = 1000
NEAR_MISS_MARGIN = 0.10  # EncoderHeadsOptions.NearMissMargin in Caveat.Core


def wilson(hits: int, total: int) -> list[float] | None:
    """95% interval for a share: where the true value may lie, given how few cases there are."""
    if total == 0:
        return None
    z = 1.959964
    p, d = hits / total, 1 + z * z / total
    centre, half = (p + z * z / (2 * total)) / d, z * math.sqrt(p * (1 - p) / total + z * z / (4 * total * total)) / d
    return [round(centre - half, 3), round(centre + half, 3)]


def share(hits: int, total: int) -> dict:
    return {"hits": hits, "total": total, "share": round(hits / total, 3) if total else None, "interval": wilson(hits, total)}


def resamples(labels, groups):
    """Random selections of whole speeches and articles, because sentences of one are not independent."""
    _, group = np.unique(groups, return_inverse=True)
    members = [np.flatnonzero(group == g) for g in range(group.max() + 1)]
    rng, done = np.random.default_rng(SEED), 0
    while done < SAMPLES:
        pick = np.concatenate([members[g] for g in rng.integers(len(members), size=len(members))])
        if labels[pick].any():
            done += 1
            yield pick


def interval(values) -> list[float]:
    return [round(float(np.percentile(values, q)), 3) for q in (2.5, 97.5)]


def read_table(name: str) -> dict[str, dict]:
    with (HERE / name).open(encoding="utf-8", newline="") as file:
        return {row["id"]: row for row in csv.DictReader((line for line in file if not line.startswith("#")), delimiter="\t")}


def model_section(rows: list[dict], types: list[str]) -> dict:
    """The model and TF-IDF on sentences they had not seen, weighted to how common the techniques are in the corpora."""
    app, tfidf = read_table("encoder_scores.tsv"), read_table("tfidf_scores.tsv")
    if app.keys() != tfidf.keys():
        raise SystemExit("encoder_scores.tsv and tfidf_scores.tsv do not hold the same sentences.")
    rows = [r for r in rows if r["id"] in app]
    if len(rows) != len(app):
        raise SystemExit("Some sentences with a score have no label.")
    result = {}
    for place, lang in (("real_czech", "cs"), ("real_english", "en")):
        for t in types:
            use = [r for r in rows if r["lang"] == lang and r["labels"][t] is not None]
            y = np.array([r["labels"][t] for r in use], dtype=int)
            weight = np.array([float(app[r["id"]]["weight"]) for r in use])
            values = {m: np.array([float(table[r["id"]][t]) for r in use]) for m, table in (("tfidf", tfidf), ("app", app))}
            ap = lambda m, pick: average_precision_score(y[pick], values[m][pick], sample_weight=weight[pick])
            samples = {m: [] for m in values}
            for pick in resamples(y, np.array([app[r["id"]]["group"] for r in use])):
                for m in values:
                    samples[m].append(ap(m, pick))
            entry = {"sentences": len(use), "positives": int(y.sum()), "chance_average_precision": round(float(np.average(y, weights=weight)), 4)}
            for m in values:
                precision, recall, _ = precision_recall_curve(y, values[m], sample_weight=weight)
                entry[m] = {"average_precision": round(float(ap(m, np.arange(len(y)))), 3), "interval": interval(samples[m]),
                            "recall_at_precision_0.80": round(float(recall[precision >= 0.80].max()), 3)}
            entry["app_minus_tfidf"] = {
                "difference": round(entry["app"]["average_precision"] - entry["tfidf"]["average_precision"], 3),
                "interval": interval(np.subtract(samples["app"], samples["tfidf"]))}
            result.setdefault(place, {})[t] = entry
    return result


def near_section(rows: list[dict], types: list[str]) -> dict:
    """Czech sentences just below a threshold of the app, which it shows only on request (EncoderHeadsClassifier.cs)."""
    app = read_table("encoder_scores.tsv")
    heads = json.loads((HERE.parent / "Caveat.App/Resources/Raw/encoder/heads.json").read_text(encoding="utf-8"))
    limits = {h["id"]: h["threshold"] for h in heads["types"] if h["threshold"] <= 1}  # above 1 the type is switched off
    rows = [r for r in rows if r["lang"] == "cs" and r["id"] in app]
    weight = np.array([float(app[r["id"]]["weight"]) for r in rows])
    near = {}
    for t in (t for t in types if t in limits):
        distance = limits[t] - soften(np.array([float(app[r["id"]][t]) for r in rows]))  # on the scale of the app
        near[t] = (distance > 0) & (distance <= NEAR_MISS_MARGIN)
    result = {"margin": NEAR_MISS_MARGIN, "share_of_sentences": round(float(np.average(np.any(list(near.values()), axis=0), weights=weight)), 4)}
    for t, is_near in near.items():
        use = is_near & np.array([r["labels"][t] is not None for r in rows])
        labels = np.array([bool(r["labels"][t]) for r in rows])
        result[t] = {"near": int(is_near.sum()), "with_label": int(use.sum()), "positives": int((use & labels).sum()),
                     "weighted_share_positive": round(float(np.average(labels[use], weights=weight[use])), 3)}
    return result


def label_section(rows: list[dict], types: list[str]) -> dict:
    """What the language model answered, and how often it contradicted itself when asked in the other language."""
    fired, result = read_table("rules.tsv"), {}
    for t in types:
        twice = [r["answers"][t] for r in rows if len(r["answers"][t]) == 2]
        yes_no = sum(a >= 0.5 > b for a, b in twice)
        no_yes = sum(a < 0.5 <= b for a, b in twice)
        both = sum(a >= 0.5 and b >= 0.5 for a, b in twice)
        czech = [r for r in rows if r["lang"] == "cs" and r["labels"][t] is not None]
        hits = [r["labels"][t] for r in czech if r["id"] in fired and t in fired[r["id"]]["types"].split(",")]
        result[t] = {
            "sentences": len(rows), "asked_twice": len(twice), "yes_both_times": both, "only_czech_yes": yes_no, "only_english_yes": no_yes,
            "same_when_any_yes": share(both, both + yes_no + no_yes),
            "rules_on_czech": {"precision": share(sum(hits), len(hits)), "recall": share(sum(hits), sum(r["labels"][t] for r in czech))}}
    return result


def main() -> None:
    counts = json.loads((HERE / "counts.json").read_text(encoding="utf-8"))
    types, posts = type_ids(), counts["posts"]
    rows = prepare.read("parlamint.jsonl") + [{"lang": "cs"} | r for r in prepare.read("muni/labels.jsonl")]  # all of MUNI is Czech
    for r in rows:
        r["labels"] = prepare.resolve({k: v for k, v in r.items() if k != "labels"}, types)
    results = {
        "labels": label_section(rows, types),
        "model": model_section(rows, types),
        "just_below_threshold": near_section(rows, types),
        "posts": posts | {"classifiers": {
            name: {t: {
                "precision": share(c["correct"], c["fired"]), "recall": share(c["correct"], posts["positives"][t]),
            } for t, c in by_type.items()} for name, by_type in posts["classifiers"].items()}},
        **{k: counts[k] for k in ("teachers", "size", "training", "export", "phone")},
    }
    (HERE / "results.json").write_text(json.dumps(results, indent=1, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
    print(f"written {HERE / 'results.json'}")


if __name__ == "__main__":
    main()
