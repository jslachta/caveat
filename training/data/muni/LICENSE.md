# Licence: CC BY-NC-SA 4.0

`labels.jsonl` holds labels made in this project by the language model Qwen3-14B for sentences of the MU-NLPC/Propaganda corpus, and the ids that join them.
It is licensed under Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International, the licence of the corpus:
https://creativecommons.org/licenses/by-nc-sa/4.0/ (legal code: https://creativecommons.org/licenses/by-nc-sa/4.0/legalcode).

The texts are not included. `training/fill_muni.py` adds them from your own copy of the corpus.

Source: MU-NLPC/Propaganda, Masaryk University, https://huggingface.co/datasets/MU-NLPC/Propaganda
Changes: articles were split into sentences, a part of the sentences was selected and labeled again with other definitions
(`training/types.yaml`). The labels are not those of the corpus and its authors do not endorse them.

Aleš Horák, Radoslav Sabol, Ondřej Herman and Vít Baisa: Recognition of propaganda techniques in newspaper texts: Fusion of
content and style analysis. Expert Systems with Applications, Elsevier, 2024. https://doi.org/10.1016/j.eswa.2024.124085
