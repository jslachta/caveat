"""Step 4: turns the trained model into the files the app reads.

1. ONNX: a format that runs without Python.
2. int8: weights stored as whole numbers from -128 to 127, a quarter of the size.
3. Vocabulary: rows for other scripts are removed (vocabulary.py), half of the rest.
4. heads.json: the heads, a threshold for each and the SHA-256 of the encoder they belong to.
5. Reference token ids and scores, which the .NET tests compare the app with.

Usage:  python 4_export.py [--smoke] [--encoder=<key>] [--weights=<model.pt>] [--install]
        --install copies the model into the app and the reference values into data/parity/
Output: work/<full|smoke>/model/{encoder.int8.onnx, sentencepiece.bpe.model, heads.json}, parity/, export.json
"""

import hashlib
import json
import os
import shutil
import sys
import warnings
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
import onnx
import onnxruntime as ort
import torch
import yaml
from onnxruntime.quantization import QuantType, quantize_dynamic
from sklearn.metrics import precision_recall_curve
from tokenizers import Tokenizer

from common import DATA, ROOT, SEED, SMOKE, SMOKE_NOTE, WORK, Encoder, chosen_encoder, option, type_ids
from model import DEVICE, MAX_TOKENS, Classifier, TrainingData, scores
from vocabulary import prune

VERSION = "smoke, useless" if SMOKE else "1.0"
# Of the warnings on real Czech sentences, four of five should be right. This number was chosen by a person: a higher
# one gives fewer warnings. "Right" means: as the language model labeled them.
PRECISION, MIN_POSITIVES = 0.80, 50
# The trained model is nearly always almost sure, so its scores crowd just below 1 and a threshold there would need many
# digits. Dividing what goes into the final S-curve spreads them out; the order of sentences stays the same.
SOFTEN = 4.0
COMPARED = 1000  # sentences with the highest scores, and as many random ones, to check the exported files on
NEVER = 1.01  # threshold of a type that is switched off or cannot reach the precision: no score gets there
APP_MODEL = ROOT.parent / "Caveat.App" / "Resources" / "Raw" / "encoder"


def soften(values: np.ndarray) -> np.ndarray:
    values = np.clip(values.astype(np.float64), 1e-12, 1 - 1e-7)
    return 1 / (1 + ((1 - values) / values) ** (1 / SOFTEN))


def choose_threshold(labels: np.ndarray, values: np.ndarray, weight: np.ndarray) -> tuple[float, float, float | None]:
    """The threshold that finds the most and still keeps the precision, with its recall and precision."""
    best = (NEVER, 0.0, None)
    for precision, recall, threshold in zip(*precision_recall_curve(labels, values, sample_weight=weight)):
        if precision >= PRECISION and recall > best[1]:
            best = (float(threshold), float(recall), float(precision))
    return best


def thresholds(data: TrainingData, cv_scores: np.ndarray, types: list[str]) -> dict[str, dict]:
    """Only types that types.yaml calls active and that have enough Czech examples get a threshold.

    If the sentences of the repository are too few, yours from data/extra/ are counted too. The precision is then only as
    good as your selection: hand-picked examples make a technique look more common than it is and the threshold too low.
    """
    kinds = yaml.safe_load((ROOT / "types.yaml").read_text(encoding="utf-8"))["types"]
    active = {k["id"] for k in kinds if k["status"] == "active"}
    result = {}
    for column, t in enumerate(types):
        use, source = (data.known[:, column] == 1) & data.real_czech, "real_cs"
        if t in active and data.labels[use, column].sum() < MIN_POSITIVES:
            use, source = (data.known[:, column] == 1) & data.czech, "real_cs_and_yours"
        labels = data.labels[use, column].astype(int)
        method, (threshold, recall, precision) = "off", (NEVER, 0.0, None)
        if t in active and (SMOKE or labels.sum() >= MIN_POSITIVES):
            method, (threshold, recall, precision) = source, choose_threshold(labels, cv_scores[use, column], data.weight[use])
        result[t] = {
            "threshold": round(threshold, 5),
            "training": {
                "method": method, "target_precision": PRECISION,
                "positives": int(labels.sum()), "negatives": int((1 - labels).sum()),
                "cv_recall_at_threshold": round(recall, 3),
                "cv_precision_at_threshold": None if precision is None else round(precision, 3),
            },
        }
    return result


class AppModel:
    """The exported files used the way the app uses them: one sentence at a time, encoder, average, heads."""

    def __init__(self, onnx_path: Path, tokenizer_path: Path, heads: dict):
        self.settings, self.types = heads["encoder"], heads["types"]
        self.tokenizer = Tokenizer.from_file(str(tokenizer_path))
        self.tokenizer.no_padding()
        self.tokenizer.no_truncation()
        one_thread = ort.SessionOptions()
        one_thread.intra_op_num_threads = 1  # sentences are short; several at once are faster than one on several threads
        self.session = ort.InferenceSession(str(onnx_path), one_thread, providers=["CPUExecutionProvider"])
        self.weights = np.array([t["weights"] for t in self.types])
        self.bias = np.array([t["bias"] for t in self.types])

    def ids(self, text: str, max_tokens: int) -> list[int]:
        ids = self.tokenizer.encode(text).ids
        return ids if len(ids) <= max_tokens else ids[:max_tokens - 1] + ids[-1:]

    def scores(self, text: str) -> np.ndarray:
        ids = np.array([self.ids(self.settings["prefix"] + text, self.settings["max_tokens"])], dtype=np.int64)
        vector = self.session.run(None, {"input_ids": ids, "attention_mask": np.ones_like(ids)})[0][0].mean(axis=0)
        if self.settings["normalize"]:
            vector = vector / np.linalg.norm(vector)
        return 1 / (1 + np.exp(-(self.weights @ vector + self.bias)))


def export_onnx(model: Classifier, data: TrainingData, path: Path) -> None:
    class TokenVectors(torch.nn.Module):
        """Only the encoder; averaging and heads are simple enough to be done in C#."""

        def __init__(self):
            super().__init__()
            self.encoder = model.encoder

        def forward(self, input_ids, attention_mask):
            return self.encoder(input_ids=input_ids, attention_mask=attention_mask).last_hidden_state

    _, ids, mask = next(data.batches([0]))
    names = ["input_ids", "attention_mask", "last_hidden_state"]
    with warnings.catch_warnings():
        warnings.simplefilter("ignore")  # about details of the export; the comparison of scores in main() is the real check
        # eval(): afterwards torch puts the model back into the mode of the wrapper, and training mode adds random noise.
        torch.onnx.export(
            TokenVectors().eval(), (ids, mask), str(path), input_names=names[:2], output_names=names[2:],
            dynamic_axes={n: {0: "batch", 1: "tokens"} for n in names}, opset_version=17, dynamo=False)


def make_weights_unsigned(path: Path) -> None:
    """Moves the weights from -128..127 to 0..255 together with their zero point, so the result stays the same.

    With signed weights, x86 processors without VNNI instructions clip sums that do not fit into 16 bits, and the
    scores then differ from one computer to another. With unsigned ones they do not.
    """
    network = onnx.load(str(path))
    numbers = {i.name: i for i in network.graph.initializer}
    products = [node for node in network.graph.node if node.op_type == "MatMulInteger"]
    for name in {name for node in products for name in (node.input[1], node.input[3])}:  # weights and their zero points
        signed = onnx.numpy_helper.to_array(numbers[name])
        numbers[name].CopyFrom(onnx.numpy_helper.from_array((signed.astype(np.int16) + 128).astype(np.uint8), name))
    onnx.save(network, str(path))


def heads_file(encoder: Encoder, onnx_path: Path, weights: np.ndarray, bias: np.ndarray, chosen: dict[str, dict]) -> dict:
    return {
        "version": VERSION,
        "encoder": {
            "id": f"{encoder.repo}@{encoder.revision[:12]}+finetuned",
            "sha256": hashlib.sha256(onnx_path.read_bytes()).hexdigest(),
            "prefix": encoder.prefix, "pooling": encoder.pooling, "normalize": encoder.normalize,
            "max_tokens": MAX_TOKENS, "dimension": int(weights.shape[1]),
        },
        "types": [
            {"id": t, "weights": [round(float(w), 6) for w in weights[i]], "bias": round(float(bias[i]), 6)} | chosen[t]
            for i, t in enumerate(chosen)
        ],
    }


def reference_sentences() -> list[str]:
    """100 Czech and 100 English sentences: the examples in types.yaml, then data/tokenization_sentences.tsv."""
    rows = []
    for t in yaml.safe_load((ROOT / "types.yaml").read_text(encoding="utf-8"))["types"]:
        for group in ("positive", "negative"):
            rows += [(lang, text) for lang in ("cs", "en") for text in t[group][lang]]
        rows += [(lang, case["text"][lang]) for case in t["borderline"] for lang in ("cs", "en")]
    lines = (DATA / "tokenization_sentences.tsv").read_text(encoding="utf-8").splitlines()
    rows += [tuple(line.split("\t", 1)) for line in lines if line.strip()]
    return [text for lang in ("cs", "en") for text in [t for l, t in rows if l == lang][:100]]


def write_reference(app: AppModel, out: Path) -> None:
    sentences, types = reference_sentences(), [t["id"] for t in app.types]
    out.mkdir(parents=True, exist_ok=True)
    ids = ",\n".join(json.dumps({"text": s, "ids": app.ids(s, 512)}, ensure_ascii=False) for s in sentences)
    (out / "token_ids.json").write_text(f"[\n{ids}\n]\n", encoding="utf-8", newline="\n")
    samples = [{"text": s, "scores": dict(zip(types, app.scores(s).tolist()))} for s in sentences[::4]]
    content = {"encoder_sha256": app.settings["sha256"], "onnxruntime": ort.__version__, "samples": samples}
    (out / "encoder_scores.json").write_text(json.dumps(content, ensure_ascii=False, indent=1) + "\n", encoding="utf-8", newline="\n")


def main() -> None:
    encoder, types = chosen_encoder(), type_ids()
    data = TrainingData(encoder, types)
    cv = np.load(WORK / "cv_scores.npz")
    trained_model = torch.load(option("weights", str(WORK / "model.pt")), map_location="cpu")
    if str(cv["key"]) != data.key():
        raise SystemExit("cv_scores.npz comes from other sentences or another encoder. Run 2_evaluate.py again.")
    if trained_model["key"] != data.key():
        raise SystemExit("model.pt comes from other sentences or another encoder. Run 3_train.py again.")
    model = Classifier(encoder, len(types))
    model.load_state_dict(trained_model["weights"])
    model.eval()

    out, parts = WORK / "model", WORK / "export"
    for directory in (out, parts):
        directory.mkdir(parents=True, exist_ok=True)
    export_onnx(model, data, parts / "encoder.onnx")
    quantize_dynamic(str(parts / "encoder.onnx"), str(parts / "encoder.int8.onnx"), weight_type=QuantType.QInt8)
    make_weights_unsigned(parts / "encoder.int8.onnx")
    before, after = prune(parts / "encoder.int8.onnx", encoder.dir / "sentencepiece.bpe.model", encoder.dir / "tokenizer.json", out)
    (out / "tokenizer.json").replace(parts / "tokenizer.json")  # for Python only, the app does not need it
    weights, bias = model.head.weight.detach().numpy() / SOFTEN, model.head.bias.detach().numpy() / SOFTEN
    cv_scores = soften(cv["scores"])
    heads = heads_file(encoder, out / "encoder.int8.onnx", weights, bias, thresholds(data, cv_scores, types))
    (out / "heads.json").write_text(json.dumps(heads, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")

    # Did the smaller files change what the model says?
    app = AppModel(out / "encoder.int8.onnx", parts / "tokenizer.json", heads)
    write_reference(app, WORK / "parity")
    full = AppModel(parts / "encoder.int8.onnx", encoder.dir / "tokenizer.json", heads)
    order = np.argsort(-cv_scores.max(axis=1), kind="stable")
    compared = np.concatenate([order[:COMPARED], np.random.default_rng(SEED).permutation(order[COMPARED:])[:COMPARED]])
    texts = [data.rows[i]["text"] for i in compared]
    trained = soften(scores(model.to(DEVICE), data, compared))
    with ThreadPoolExecutor(max(1, (os.cpu_count() or 2) // 2)) as pool:
        quantized, exported = (np.stack(list(pool.map(m.scores, texts))) for m in (full, app))
    limits = np.array([t["threshold"] for t in heads["types"]])
    report = {
        "smoke": SMOKE, "compared_sentences": len(compared), "encoder_sha256": heads["encoder"]["sha256"],
        "megabytes": {
            "onnx": round((parts / "encoder.onnx").stat().st_size / 1e6, 1),
            "int8": round((parts / "encoder.int8.onnx").stat().st_size / 1e6, 1),
            "int8_pruned": round((out / "encoder.int8.onnx").stat().st_size / 1e6, 1),
        },
        "vocabulary": {"before": before, "after": after},
        "decisions_changed": {
            "by_int8": int(((trained >= limits) != (quantized >= limits)).sum()),
            "by_pruning": int(((quantized >= limits) != (exported >= limits)).sum()),
        },
        "types": {t["id"]: {"threshold": t["threshold"]} | t["training"] for t in heads["types"]},
    }
    text = json.dumps(report, indent=1)
    (WORK / "export.json").write_text(text + "\n", encoding="utf-8", newline="\n")
    print(text)

    if "--install" in sys.argv:
        if SMOKE:
            raise SystemExit("A smoke model must not get into the app.")
        for file in out.iterdir():
            shutil.copyfile(file, APP_MODEL / file.name)
        for file in (WORK / "parity").iterdir():
            shutil.copyfile(file, DATA / "parity" / file.name)
        print(f"installed in {APP_MODEL}")
    if SMOKE:
        print(SMOKE_NOTE)


if __name__ == "__main__":
    main()
