# Licence of the model: CC BY-NC-SA 4.0

The weights in this directory (`encoder.int8.onnx`, `heads.json`) are freely available for non-commercial use under
Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International:
https://creativecommons.org/licenses/by-nc-sa/4.0/ (legal code: https://creativecommons.org/licenses/by-nc-sa/4.0/legalcode).
An application built with them is for non-commercial use as well. The source code of the repository is under Apache-2.0.

Why: part of the training sentences comes from the MU-NLPC/Propaganda corpus of Masaryk University, which has this licence.
Whether its terms carry over to weights is not settled; this is the cautious reading.

Built from:

- `sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2`, Apache-2.0,
  https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2 .
  Changes: fine-tuned on labeled sentences, exported to ONNX, quantized to int8, vocabulary for other scripts removed.
  `sentencepiece.bpe.model` is its tokenizer model with the same part of the vocabulary removed, under Apache-2.0.
- Training data: see `training/data/LICENSE.md` and `NOTICE`.
