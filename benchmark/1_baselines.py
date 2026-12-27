"""Scores of two simple competitors of the model.

tfidf   a classic method without any neural network: counts of short groups of letters and logistic regression.
        Settings are common defaults, nothing was tuned. The same sentences and the same five folds as the model.
rules   the fixed word patterns of RuleBasedClassifier; they only say yes or no. On all labeled sentences.

Usage:  (in training/) uv run python ../benchmark/1_baselines.py       after 1_prepare.py; needs the MUNI sentences
Output: benchmark/tfidf_scores.tsv, benchmark/rules.tsv (only sentences where a rule fired)
"""

import importlib
import json
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np
from joblib import Parallel, delayed
from sklearn.feature_extraction.text import TfidfVectorizer
from sklearn.linear_model import LogisticRegression
from sklearn.model_selection import StratifiedGroupKFold
from sklearn.pipeline import make_pipeline

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "training"))
prepare = importlib.import_module("1_prepare")
from common import SEED, WORK, type_ids  # noqa: E402


def tfidf_scores(rows: list[dict], types: list[str]) -> np.ndarray:
    texts = np.array([r["text"] for r in rows], dtype=object)
    present = np.array([[r["labels"][t] is True for t in types] for r in rows])
    known = np.array([[r["labels"][t] is not None for t in types] for r in rows])
    folds = StratifiedGroupKFold(n_splits=5, shuffle=True, random_state=SEED)  # the same as in training/2_evaluate.py
    splits = list(folds.split(texts, present.max(axis=1).astype(np.float32), [r["group"] for r in rows]))

    def predict(training, testing, column):
        use = training[known[training, column]]
        model = make_pipeline(
            TfidfVectorizer(analyzer="char_wb", ngram_range=(2, 5), min_df=2, sublinear_tf=True),
            LogisticRegression(class_weight="balanced", max_iter=1000))
        model.fit(texts[use], present[use, column])
        return testing, column, model.predict_proba(texts[testing])[:, 1]

    scores = np.zeros(present.shape)
    jobs = (delayed(predict)(training, testing, c) for training, testing in splits for c in range(len(types)))
    for testing, column, values in Parallel(n_jobs=4)(jobs):
        scores[testing, column] = values
    return scores


def rules_fired(rows: list[dict]) -> dict[str, list[str]]:
    with tempfile.TemporaryDirectory() as directory:
        source, target = Path(directory) / "in.jsonl", Path(directory) / "out.jsonl"
        source.write_text("".join(json.dumps({k: r[k] for k in ("id", "text", "lang")}) + "\n" for r in rows), encoding="utf-8")
        subprocess.run(
            ["dotnet", "run", "--project", str(HERE.parent / "Caveat.Eval"), "--", str(HERE.parent / "eval" / "examples"),
             "--classifier", "rules", "--label", str(source), str(target)], check=True, stdout=subprocess.DEVNULL)
        return {r["id"]: r["types"] for r in map(json.loads, target.open(encoding="utf-8")) if r["types"]}


def main() -> None:
    types = type_ids()
    rows = [json.loads(line) for line in (WORK / "sentences.jsonl").open(encoding="utf-8")]
    rows = [r for r in rows if r["source"] != "extra"]
    lines = ["\t".join(["id", *types])]
    lines += ["\t".join([r["id"], *(f"{v:.6g}" for v in values)]) for r, values in zip(rows, tfidf_scores(rows, types))]
    (HERE / "tfidf_scores.tsv").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    fired = rules_fired(prepare.read("parlamint.jsonl") + prepare.read("muni/sentences.jsonl"))
    lines = ["id\ttypes"] + [f"{i}\t{','.join(t)}" for i, t in fired.items()]
    (HERE / "rules.tsv").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    print(f"TF-IDF: {len(rows)} sentences; a rule fired in {len(fired)}")


if __name__ == "__main__":
    main()
