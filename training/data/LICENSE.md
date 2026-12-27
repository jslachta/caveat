# Licence of the data in this directory

`answers` in both files were given by Qwen3-14B (Apache-2.0, https://huggingface.co/Qwen/Qwen3-14B), see `training/0_label.py`.

| Files | Licence |
|---|---|
| `parlamint.jsonl` | sentences: CC BY 4.0, https://creativecommons.org/licenses/by/4.0/ ; labels: Apache-2.0 |
| `tokenization_sentences.tsv` | Apache-2.0, as the rest of the repository |
| `muni/` | CC BY-NC-SA 4.0, see [`muni/LICENSE.md`](muni/LICENSE.md) |

## ParlaMint

The sentences come from *Multilingual comparable corpora of parliamentary debates ParlaMint 5.0*, Tomaž Erjavec, Matyáš Kopp,
Nikola Ljubešić, Taja Kuzman Pungeršek, Maciej Ogrodniczuk et al., CLARIN.SI, 2025, http://hdl.handle.net/11356/2004,
corpora ParlaMint-CZ and ParlaMint-GB, licensed under CC BY 4.0.

Changes: the speeches were split into sentences, whitespace was normalised, sentences of 5 to 60 words were selected and
answers of a language model were added. `group` is the id of the speech in the corpus. The authors of the corpus do not endorse this project.
