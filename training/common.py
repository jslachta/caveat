"""Paths and settings shared by the numbered scripts."""

import sys
from dataclasses import dataclass
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parent
DATA = ROOT / "data"
SEED = 20261115
SMOKE = "--smoke" in sys.argv
WORK = ROOT / "work" / ("smoke" if SMOKE else "full")
SMOKE_NOTE = "SMOKE RUN: this only checks that the scripts work. The model is useless."


@dataclass(frozen=True)
class Encoder:
    key: str
    repo: str
    revision: str
    license: str
    prefix: str
    pooling: str
    normalize: bool
    tokenizer: str

    @property
    def dir(self) -> Path:
        return ROOT / "work" / "encoders" / self.key


def option(name: str, default: str) -> str:
    """Value of a --name=value argument."""
    return next((a.split("=", 1)[1] for a in sys.argv[1:] if a.startswith(f"--{name}=")), default)


def chosen_encoder() -> Encoder:
    key = option("encoder", "minilm-l12")
    known = yaml.safe_load((ROOT / "encoders.yaml").read_text(encoding="utf-8"))
    if key not in known:
        raise SystemExit(f"'{key}' is not in encoders.yaml.")
    encoder = Encoder(key=key, **known[key])
    if encoder.pooling != "mean":
        raise SystemExit(f"Pooling '{encoder.pooling}' is implemented neither here nor in the app (SentenceEncoder.cs).")
    return encoder


def type_ids() -> list[str]:
    return [t["id"] for t in yaml.safe_load((ROOT / "types.yaml").read_text(encoding="utf-8"))["types"]]
