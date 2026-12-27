"""Step 3: trains the final model on all sentences.

There is nothing left to test this model on, so nothing is measured here; what to expect of it comes from 2_evaluate.py.

Usage:  python 3_train.py [--smoke] [--encoder=<key>]        (run again after an interruption, it continues)
Output: work/<full|smoke>/model.pt
"""

import numpy as np
import torch

from common import SEED, SMOKE, SMOKE_NOTE, WORK, chosen_encoder, type_ids
from model import TrainingData, train


def main() -> None:
    encoder = chosen_encoder()
    data = TrainingData(encoder, type_ids())
    model = train(encoder, data, np.arange(data.count), SEED, "model")
    torch.save({"key": data.key(), "weights": model.state_dict()}, WORK / "model.pt")
    (WORK / "model.checkpoint.pt").unlink(missing_ok=True)
    print(f"weights in {WORK / 'model.pt'}")
    if SMOKE:
        print(SMOKE_NOTE)


if __name__ == "__main__":
    main()
