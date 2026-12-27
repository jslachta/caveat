"""The neural network and its training loop, used by 2_evaluate.py (five times) and 3_train.py (once).

The encoder turns a sentence into a vector, one linear head per type turns the vector into a score. Both are trained
together. On a CPU this takes hours, so the state is saved regularly and an interrupted run continues where it stopped.
"""

import json
import os
import time
import zlib

import numpy as np
import torch
from tokenizers import Tokenizer
from transformers import AutoModel

from common import SMOKE, WORK, Encoder
from punctuation import training_variant

EPOCHS = 1 if SMOKE else 3
BATCH = 16
MAX_TOKENS = 96  # longer sentences are cut
ENCODER_LR = 3e-5  # small: the encoder already knows the languages and should only shift
HEAD_LR = 1e-3
MAX_POSITIVE_WEIGHT = 8.0
SAVE_STEPS = 300
DEVICE = "cuda" if torch.cuda.is_available() else "cpu"


class Classifier(torch.nn.Module):
    def __init__(self, encoder: Encoder, outputs: int):
        super().__init__()
        self.encoder = AutoModel.from_pretrained(encoder.dir)
        self.normalize = encoder.normalize
        # The vocabulary matrix is most of the parameters; leaving it as it is keeps training on a CPU feasible.
        for parameter in self.encoder.get_input_embeddings().parameters():
            parameter.requires_grad = False
        self.head = torch.nn.Linear(self.encoder.config.hidden_size, outputs)

    def forward(self, input_ids, attention_mask):
        hidden = self.encoder(input_ids=input_ids, attention_mask=attention_mask).last_hidden_state
        mask = attention_mask.unsqueeze(-1).float()
        vector = (hidden * mask).sum(dim=1) / mask.sum(dim=1)
        if self.normalize:
            vector = torch.nn.functional.normalize(vector)
        return self.head(vector)


class TrainingData:
    """The sentences of 1_prepare.py as arrays. Punctuation variant of sentence i sits at index count + i."""

    def __init__(self, encoder: Encoder, types: list[str]):
        self.encoder = encoder
        self.rows = [json.loads(line) for line in (WORK / "sentences.jsonl").open(encoding="utf-8")]
        self.count = len(self.rows)
        self.texts = [encoder.prefix + r["text"] for r in self.rows]
        self.texts += [encoder.prefix + training_variant(r["id"], r["text"]) for r in self.rows]
        labels = [[r["labels"][t] for t in types] for r in self.rows]
        self.labels = np.array([[value is True for value in row] for row in labels], dtype=np.float32)
        self.known = np.array([[value is not None for value in row] for row in labels], dtype=np.float32)
        self.weight = np.array([r["weight"] for r in self.rows])  # how many sentences this one stands for
        self.czech = np.array([r["lang"] == "cs" for r in self.rows])
        self.real_czech = self.czech & np.array([r["source"] != "extra" for r in self.rows])  # chosen by us, not by you
        self.tokenizer = Tokenizer.from_file(str(encoder.dir / "tokenizer.json"))
        self.tokenizer.enable_truncation(MAX_TOKENS)
        self.tokenizer.enable_padding(pad_id=self.tokenizer.token_to_id("<pad>"), pad_token="<pad>")

    def batches(self, order: list[int]):
        for start in range(0, len(order), BATCH):
            index = order[start:start + BATCH]
            encoded = self.tokenizer.encode_batch([self.texts[i] for i in index])
            ids, mask = [e.ids for e in encoded], [e.attention_mask for e in encoded]
            yield index, torch.tensor(ids, device=DEVICE), torch.tensor(mask, device=DEVICE)

    def key(self) -> str:
        """Identifies the encoder and the data. Saved with every result, so that results of different runs never mix."""
        content = zlib.crc32("".join(self.texts).encode() + self.labels.tobytes() + self.known.tobytes())
        return f"{self.encoder.repo}@{self.encoder.revision}|{content}"


def train(encoder: Encoder, data: TrainingData, sentences: np.ndarray, seed: int, name: str) -> Classifier:
    """Trains a new model on the given sentences and their punctuation variants."""
    torch.manual_seed(seed)
    model = Classifier(encoder, data.labels.shape[1]).to(DEVICE)
    labels, known = np.vstack([data.labels] * 2), np.vstack([data.known] * 2)
    examples = np.concatenate([sentences, sentences + data.count])

    # Sentences with a technique are rare, so each of them weighs more, up to MAX_POSITIVE_WEIGHT times.
    positives = labels[examples].sum(axis=0)
    negatives = known[examples].sum(axis=0) - positives
    weight = np.minimum(negatives / np.maximum(positives, 1), MAX_POSITIVE_WEIGHT)
    weight = torch.tensor(weight, dtype=torch.float32, device=DEVICE)

    optimizer = torch.optim.AdamW(
        [
            {"params": [p for p in model.encoder.parameters() if p.requires_grad], "lr": ENCODER_LR},
            {"params": model.head.parameters(), "lr": HEAD_LR},
        ],
        weight_decay=0.01,
    )
    steps = -(-len(examples) // BATCH)
    schedule = torch.optim.lr_scheduler.LinearLR(optimizer, start_factor=1.0, end_factor=0.0, total_iters=EPOCHS * steps)
    rng = np.random.default_rng(seed)

    checkpoint = WORK / f"{name}.checkpoint.pt"
    key = f"{data.key()}|{zlib.crc32(examples.tobytes())}|{seed}|{EPOCHS}"
    first_epoch, skip = _load(checkpoint, key, model, optimizer, schedule, rng)
    if first_epoch or skip:
        print(f"{name}: continues at epoch {first_epoch + 1}, step {skip} of {steps}", flush=True)

    started = time.time()
    model.train()
    for epoch in range(first_epoch, EPOCHS):
        epoch_start = rng.bit_generator.state
        order = rng.permutation(examples).tolist()
        for step, (index, ids, mask) in enumerate(data.batches(order[skip * BATCH:]), start=skip + 1):
            loss = torch.nn.functional.binary_cross_entropy_with_logits(
                model(ids, mask), torch.tensor(labels[index], device=DEVICE),
                weight=torch.tensor(known[index], device=DEVICE), pos_weight=weight)
            loss.backward()
            torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
            optimizer.step()
            schedule.step()
            optimizer.zero_grad()
            if step == steps:
                _save(checkpoint, key, model, optimizer, schedule, rng.bit_generator.state, epoch + 1, 0)
            elif step % SAVE_STEPS == 0:
                _save(checkpoint, key, model, optimizer, schedule, epoch_start, epoch, step)
            if step == steps or step % SAVE_STEPS == 0:
                minutes = (time.time() - started) / 60
                print(f"{name}: epoch {epoch + 1} of {EPOCHS}, step {step} of {steps}, {minutes:.0f} min", flush=True)
        skip = 0
    return model.eval()


def scores(model: Classifier, data: TrainingData, sentences: np.ndarray) -> np.ndarray:
    """Scores between 0 and 1, one column per type."""
    result = np.zeros((len(sentences), data.labels.shape[1]), dtype=np.float32)
    position = {int(sentence): i for i, sentence in enumerate(sentences)}
    with torch.no_grad():
        for index, ids, mask in data.batches([int(i) for i in sentences]):
            result[[position[i] for i in index]] = torch.sigmoid(model(ids, mask)).cpu().numpy()
    return result


def _save(path, key, model, optimizer, schedule, rng_state, epoch, step) -> None:
    state = {
        "key": key, "epoch": epoch, "step": step, "rng": rng_state, "torch_rng": torch.get_rng_state(),
        "weights": {n: p.detach() for n, p in model.named_parameters() if p.requires_grad},
        "optimizer": optimizer.state_dict(), "schedule": schedule.state_dict(),
    }
    partial = path.with_suffix(".tmp")
    torch.save(state, partial)
    os.replace(partial, path)


def _load(path, key, model, optimizer, schedule, rng) -> tuple[int, int]:
    """Restores the state of an interrupted run of the same training; returns the epoch and step to continue from."""
    if not path.exists():
        return 0, 0
    state = torch.load(path, weights_only=False, map_location=DEVICE)
    if state["key"] != key:
        return 0, 0
    parameters = dict(model.named_parameters())
    with torch.no_grad():
        for name, value in state["weights"].items():
            parameters[name].copy_(value)
    optimizer.load_state_dict(state["optimizer"])
    schedule.load_state_dict(state["schedule"])
    rng.bit_generator.state = state["rng"]
    torch.set_rng_state(state["torch_rng"].cpu())
    return state["epoch"], state["step"]
