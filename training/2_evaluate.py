"""Step 2: measures how well the training works, by cross-validation.

The sentences are split into five parts. Five times, a model is trained on four of them and scores the fifth, so every
sentence gets a score from a model that has not seen it. Sentences of one speech or article always stay together.
These scores are the only honest ones: 4_export.py chooses the thresholds from them.

Usage:  python 2_evaluate.py [--smoke] [--encoder=<key>]     (run again after an interruption, it continues)
Output: work/<full|smoke>/cv_scores.npz, evaluation.json
"""

import json

import numpy as np
from sklearn.metrics import average_precision_score, precision_recall_curve
from sklearn.model_selection import StratifiedGroupKFold

from common import SEED, SMOKE, SMOKE_NOTE, WORK, chosen_encoder, type_ids
from model import TrainingData, scores, train

FOLDS = 2 if SMOKE else 5


def split(data: TrainingData):
    folds = StratifiedGroupKFold(n_splits=FOLDS, shuffle=True, random_state=SEED)
    return folds.split(data.texts[:data.count], data.labels.max(axis=1), [r["group"] for r in data.rows])


def measure(labels: np.ndarray, values: np.ndarray, weight: np.ndarray) -> dict:
    """AP: 1.0 = every sentence with the technique scored above all others. Recall: the share of such sentences found
    if the threshold is set so that four of five warnings are right. Weights make both hold for text as it comes, not for
    our selection, in which techniques are more common."""
    result = {"sentences": len(labels), "positives": int(labels.sum())}
    if 0 < labels.sum() < len(labels):
        precision, recall, _ = precision_recall_curve(labels, values, sample_weight=weight)
        result["average_precision"] = round(float(average_precision_score(labels, values, sample_weight=weight)), 3)
        result["recall_at_precision_0.80"] = round(float(recall[precision >= 0.80].max()), 3)
    return result


def main() -> None:
    encoder, types = chosen_encoder(), type_ids()
    data = TrainingData(encoder, types)
    result = np.zeros_like(data.labels)
    key = data.key()
    for fold, (training, testing) in enumerate(split(data)):
        saved = WORK / f"fold_{fold}.npz"
        if saved.exists() and str((part := np.load(saved))["key"]) == key:
            result[testing] = part["scores"]
            print(f"fold {fold}: already done", flush=True)
            continue
        model = train(encoder, data, training, SEED + fold, f"fold_{fold}")
        result[testing] = scores(model, data, testing)
        np.savez(saved, key=key, scores=result[testing])
        (WORK / f"fold_{fold}.checkpoint.pt").unlink(missing_ok=True)

    np.savez(WORK / "cv_scores.npz", key=key, scores=result)
    report = {}
    for column, t in enumerate(types):
        use = data.known[:, column] == 1
        real = use & data.real_czech
        report[t] = {
            "real_czech": measure(data.labels[real, column], result[real, column], data.weight[real]),
            "all": measure(data.labels[use, column], result[use, column], data.weight[use]),  # with English and your own
        }
    text = json.dumps({"encoder": encoder.repo, "smoke": SMOKE, "types": report}, indent=1)
    (WORK / "evaluation.json").write_text(text, encoding="utf-8")
    print(text)
    if SMOKE:
        print(SMOKE_NOTE)


if __name__ == "__main__":
    main()
