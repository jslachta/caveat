"""Removes from the encoder the vocabulary that Czech and English text never uses.

The vocabulary covers about a hundred languages and its matrix is most of the file. A row can go when its piece contains
a character outside the kept set: text without such characters can never be split into that piece, so its scores stay
exactly the same. Text in other scripts becomes "unknown" and the model cannot read it.
"""

import json
import unicodedata
from pathlib import Path

import numpy as np
import onnx
from onnx import numpy_helper
from transformers.utils import sentencepiece_model_pb2_new as sentencepiece_model

SPECIAL = 4  # <s>, <pad>, </s>, <unk>
# Slovak and German letters are kept for names, which are common in Czech texts.
LETTERS = set("áčďéěíňóřšťúůýž" + "äĺľôŕ" + "öüß")
LETTERS |= {c.upper() for c in LETTERS if len(c.upper()) == 1}
EMOJI = ((0x1F000, 0x1FAFF), (0x2190, 0x21FF), (0x2600, 0x27BF), (0x2B00, 0x2BFF), (0xFE0F, 0xFE0F), (0x200D, 0x200D), (0x20E3, 0x20E3))


def is_kept(c: str) -> bool:
    code = ord(c)
    if 32 <= code < 127 or c in LETTERS or c == "▁":  # ▁ marks the start of a word
        return True
    if any(first <= code <= last for first, last in EMOJI):
        return True
    return 0xA0 <= code <= 0xBF or c in "×÷" or (code < 0x3000 and unicodedata.category(c)[0] in "PS")


def prune(encoder: Path, sentencepiece: Path, tokenizer: Path, out: Path) -> tuple[int, int]:
    """Writes the three files without the removed rows to the directory out; returns the old and new vocabulary size."""
    settings = json.loads(tokenizer.read_text(encoding="utf-8"))
    vocabulary = settings["model"]["vocab"]
    added = {t["content"] for t in settings["added_tokens"][SPECIAL:]}  # <mask>, used only when the encoder was made
    keep = [i for i, (piece, _) in enumerate(vocabulary) if i < SPECIAL or (piece not in added and all(map(is_kept, piece)))]

    model = onnx.load(str(encoder))
    matrix = max((i for i in model.graph.initializer if len(i.dims) == 2), key=lambda i: i.dims[0])
    if matrix.dims[0] < len(vocabulary) or not any(n.op_type == "Gather" and matrix.name in n.input for n in model.graph.node):
        raise SystemExit(f"{matrix.name} is not the vocabulary matrix.")
    matrix.CopyFrom(numpy_helper.from_array(numpy_helper.to_array(matrix)[np.array(keep)], matrix.name))
    onnx.save(model, str(out / "encoder.int8.onnx"))

    # The SentencePiece file (read by the app) numbers the same pieces one lower and has three special ones.
    pieces = sentencepiece_model.ModelProto.FromString(sentencepiece.read_bytes())
    if any(pieces.pieces[i - 1].piece != vocabulary[i][0] for i in keep[SPECIAL:]):
        raise SystemExit("The SentencePiece file and tokenizer.json do not hold the same vocabulary.")
    kept_pieces = [pieces.pieces[i] for i in range(SPECIAL - 1)] + [pieces.pieces[i - 1] for i in keep[SPECIAL:]]
    copies = [sentencepiece_model.ModelProto.SentencePiece.FromString(p.SerializeToString()) for p in kept_pieces]
    del pieces.pieces[:]
    pieces.pieces.extend(copies)
    (out / "sentencepiece.bpe.model").write_bytes(pieces.SerializeToString())

    settings["model"]["vocab"] = [vocabulary[i] for i in keep]
    settings["added_tokens"] = settings["added_tokens"][:SPECIAL]
    (out / "tokenizer.json").write_text(json.dumps(settings, ensure_ascii=False), encoding="utf-8")
    return len(vocabulary), len(keep)
