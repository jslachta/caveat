"""Step 5: did your change help? Compares the model you trained with the one in the app, on the same sentences.

Both models are measured on sentences they had not seen in training, with the labels you have now:
  ours   sentences of this repository; the scores of the model in the app are in benchmark/encoder_scores.tsv
  yours  your sentences from data/extra/; the model in the app has never seen them, so it simply scores them

Run it after 2_evaluate.py and before "4_export.py --install", which replaces the model in the app.

Usage:  python 5_compare.py              [--smoke]
        python 5_compare.py --save       after --install: your model becomes the one that later runs are compared with
Output: work/<full|smoke>/comparison.json
"""

import csv
import json
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np
from sklearn.metrics import average_precision_score

from common import ROOT, SEED, SMOKE, SMOKE_NOTE, WORK, chosen_encoder, type_ids
from model import TrainingData

SAVED = ROOT.parent / "benchmark" / "encoder_scores.tsv"
HEADS = ROOT.parent / "Caveat.App" / "Resources" / "Raw" / "encoder" / "heads.json"
SAMPLES = 1000
ENOUGH = 50  # sentences with the technique; with fewer the result is mostly chance


def app_scores(texts: list[str], types: list[str]) -> np.ndarray:
    with tempfile.TemporaryDirectory() as directory:
        path = Path(directory) / "sentences.txt"
        path.write_text("".join(" ".join(t.split()) + "\n" for t in texts), encoding="utf-8")
        output = subprocess.run(
            ["dotnet", "run", "--project", str(ROOT.parent / "Caveat.Eval"), "--", "--classifier", "encoder", "--score", str(path)],
            check=True, capture_output=True, cwd=ROOT.parent).stdout.decode("utf-8-sig").splitlines()
    header = next(i for i, line in enumerate(output) if line.count("\t") == len(types))
    names = [n.split(" ")[0] for n in output[header].split("\t")[:-1]]
    rows = [[float(v.strip("*")) for v in line.split("\t")[:-1]] for line in output[header + 1:header + 1 + len(texts)]]
    return np.array(rows)[:, [names.index(t) for t in types]]


def compare(labels, before, after, weight, groups) -> dict:
    """The difference of average precision and its 95% interval. Whole speeches and articles are drawn, not sentences."""
    result = {"sentences": len(labels), "positives": int(labels.sum())}
    if not 0 < labels.sum() < len(labels):
        return result | {"verdict": "nothing to measure"}
    score = lambda values, pick: average_precision_score(labels[pick], values[pick], sample_weight=weight[pick])
    everything = np.arange(len(labels))
    result |= {"before": round(score(before, everything), 3), "after": round(score(after, everything), 3)}
    _, group = np.unique(groups, return_inverse=True)
    members = np.split(np.argsort(group, kind="stable"), np.cumsum(np.bincount(group))[:-1])
    rng, differences = np.random.default_rng(SEED), []
    while len(differences) < SAMPLES:
        pick = np.concatenate([members[g] for g in rng.integers(len(members), size=len(members))])
        if labels[pick].any():
            differences.append(score(after, pick) - score(before, pick))
    low, high = np.percentile(differences, [2.5, 97.5])
    if labels.sum() < ENOUGH:
        verdict = f"too few sentences with the technique to tell (fewer than {ENOUGH})"
    else:
        verdict = "better" if low > 0 else "worse" if high < 0 else "no proven change"
    return result | {"difference": round(result["after"] - result["before"], 3), "interval": [round(low, 3), round(high, 3)], "verdict": verdict}


def main() -> None:
    types, data = type_ids(), TrainingData(chosen_encoder(), type_ids())
    cv = np.load(WORK / "cv_scores.npz")
    if str(cv["key"]) != data.key():
        raise SystemExit("cv_scores.npz comes from other sentences or another encoder. Run 2_evaluate.py again.")
    app = json.loads(HEADS.read_text(encoding="utf-8"))["encoder"]["sha256"]
    groups = np.unique([r["group"] for r in data.rows], return_inverse=True)[1]
    extra = np.array([r["source"] == "extra" for r in data.rows])

    if "--save" in sys.argv:
        mine = WORK / "model" / "heads.json"
        if SMOKE or not mine.exists() or json.loads(mine.read_text(encoding="utf-8"))["encoder"]["sha256"] != app:
            raise SystemExit("The app does not hold the model from work/full. Run 4_export.py --install first.")
        lines = [f"# {app}", "\t".join(["id", "group", "weight", *types])]
        for row, group, values in zip(data.rows, groups, cv["scores"]):
            if row["source"] != "extra":
                lines.append("\t".join([row["id"], str(group), f"{row['weight']:g}", *(f"{v:.8g}" for v in values)]))
        SAVED.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
        print(f"{len(lines) - 2} sentences saved in {SAVED}")
        return

    with SAVED.open(encoding="utf-8", newline="") as file:
        saved_for = file.readline().strip("# \r\n")
        saved = {r["id"]: [float(r[t]) if t in r else np.nan for t in types] for r in csv.DictReader(file, delimiter="\t")}
    if saved_for != app:
        raise SystemExit("The model in the app is not the one benchmark/encoder_scores.tsv belongs to. Compare before "
                         "--install, or restore Caveat.App/Resources/Raw/encoder from git.")
    before = np.full(cv["scores"].shape, np.nan)
    for i, row in enumerate(data.rows):
        before[i] = saved.get(row["id"], np.nan)
    if extra.any():
        before[extra] = app_scores([r["text"] for r in np.array(data.rows, dtype=object)[extra]], types)

    report = {"smoke": SMOKE}
    for name, part in (("ours", ~extra), ("yours", extra)):
        for column, t in enumerate(types):
            use = part & (data.known[:, column] == 1) & ~np.isnan(before[:, column])
            if use.any():
                report.setdefault(name, {})[t] = compare(
                    data.labels[use, column].astype(int), before[use, column], cv["scores"][use, column], data.weight[use], groups[use])
    (WORK / "comparison.json").write_text(json.dumps(report, indent=1) + "\n", encoding="utf-8", newline="\n")
    print("Average precision, 0 to 1. The interval is where the true difference may lie.\n")
    for name in ("ours", "yours"):
        for t, r in report.get(name, {}).items():
            change = f"{r['before']:.3f} -> {r['after']:.3f}, {r['difference']:+.3f} ({r['interval'][0]:+.3f} to {r['interval'][1]:+.3f})  " if "before" in r else ""
            print(f"{name:6}{t:15}{r['positives']:5} of {r['sentences']:6}  {change}{r['verdict']}")
    print("\nTraining twice on the same data also gives two different models, so do not trust a small difference.")
    if SMOKE:
        print(SMOKE_NOTE)


if __name__ == "__main__":
    main()
