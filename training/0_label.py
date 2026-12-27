"""Step 0: an open language model labels sentences on a graphics card.

For every sentence and technique the model gets the definition from types.yaml and answers yes or no. It is asked twice:
with Czech and with English instructions. A technique counts as present only if both answers are yes. To save time the
second question is asked only where the first answer was not a clear no.

The answers in data/ were made this way. Use it to label your own sentences, or skip it and label them by hand.

Usage:  python 0_label.py label --input=<sentences.jsonl> [--teacher=<4b|8b|14b|32b>]    default 14b, used for data/
        python 0_label.py pilot --input=<decided.jsonl>   [--teacher=...]    compares the teacher with a person
        --batch=<n>  sentences at once (default 48; less if memory runs out)
Input:  one JSON object per line: {"text": "...", "lang": "cs"}, optionally "group" (one article, one speech);
        for pilot also "labels": {"name_calling": true, ...}, the decisions of the person
Output: data/extra/<name of the input>.jsonl; work/labels/ keeps the answers, an interrupted run continues
"""

import json
import sys
import time
from pathlib import Path

import numpy as np
import torch
import yaml
from transformers import AutoModelForCausalLM, AutoTokenizer, DynamicCache

from common import DATA, ROOT, option

TEACHERS = {  # all Apache-2.0
    "4b": ("Qwen/Qwen3-4B", "1cfa9a7208912126459214e8b04321603b3df60c"),
    "8b": ("Qwen/Qwen3-8B", "b968826d9c46dd6066d109eabc6255188de91218"),
    "14b": ("Qwen/Qwen3-14B", "40c069824f4251a91eefaf281ebe4c544efd3e18"),
    "32b": ("Qwen/Qwen3-32B", "9216db5781bf21249d130ec9da846c4624c16137"),  # needs 80 GB of memory and --batch=24
}
ASK_AGAIN = 0.05  # the second question is asked from this probability of "yes" up
MAX_TOKENS = 200  # longer sentences are cut
DEVICE = "cuda" if torch.cuda.is_available() else "cpu"
MARK = "@@SENTENCE@@"
TEXTS = {
    "cs": {
        "intro": "Posuzuješ, zda jedna věta používá manipulativní techniku „{name}“.",
        "rules": "Pravidla:\n- Hodnoť formu, ne pravdivost ani názor autora.\n- V pochybnosti odpověz Ne.\n"
                 "- Přímou citaci hodnoť jako vlastní větu.\n- Nepřímá řeč a převyprávění cizích slov se nepočítají: Ne.\n"
                 "- Zjevná ironie a nadsázka se nepočítají: Ne.",
        "definition": "Definice: ", "examples": "Příklady:", "ask": "Odpověz jen Ano, nebo Ne.\n\nVěta:\n",
        "yes": "Ano", "no": "Ne",
    },
    "en": {
        "intro": 'You judge whether a single sentence uses the manipulative technique "{name}".',
        "rules": "Rules:\n- Judge the form, not the truth or the opinion.\n- When in doubt, answer No.\n"
                 "- Judge a direct quotation like any other sentence.\n- Reported speech does not count: No.\n"
                 "- Obvious irony or hyperbole does not count: No.",
        "definition": "Definition: ", "examples": "Examples:", "ask": "Answer only Yes or No.\n\nSentence:\n",
        "yes": "Yes", "no": "No",
    },
}


def read(path) -> list[dict]:
    return [json.loads(line) for line in path.open(encoding="utf-8")] if path.exists() else []


def instructions(kind: dict, lang: str) -> str:
    t = TEXTS[lang]
    examples = [(s, t["yes"]) for s in kind["positive"][lang]] + [(s, t["no"]) for s in kind["negative"][lang]]
    examples += [(b["text"][lang], t["yes"] if b["decision"] == "positive" else t["no"]) for b in kind["borderline"]]
    return "\n\n".join([
        t["intro"].format(name=kind["name"][lang]), t["definition"] + kind["definition"][lang].strip(), t["rules"],
        t["examples"] + "\n" + "\n".join(f"- {s} → {a}" for s, a in examples)])


class Teacher:
    def __init__(self, key: str):
        repo, revision = TEACHERS[key]
        source = option("model-dir", repo)  # a local directory, for testing the script
        where = {} if source != repo else {"revision": revision}
        self.tokenizer = AutoTokenizer.from_pretrained(source, **where)
        dtype = torch.bfloat16 if DEVICE == "cuda" else torch.float32
        self.model = AutoModelForCausalLM.from_pretrained(source, dtype=dtype, **where).to(DEVICE).eval()
        self.batch = int(option("batch", "48"))

    def probabilities(self, kind: dict, lang: str, texts: list[str]):
        """Yields (indexes, probabilities of "yes", share of all probability that went to yes or no)."""
        t = TEXTS[lang]
        prompt = self.tokenizer.apply_chat_template(
            [{"role": "system", "content": instructions(kind, lang)}, {"role": "user", "content": t["ask"] + MARK}],
            tokenize=False, add_generation_prompt=True, enable_thinking=False)
        before, after = prompt.split(MARK)
        encode = lambda text: self.tokenizer.encode(text, add_special_tokens=False)
        yes, no = encode(t["yes"])[0], encode(t["no"])[0]
        if yes == no:
            raise SystemExit("Yes and no start with the same token, the answers cannot be told apart.")
        ending = encode(after)
        rows = [encode(text)[:MAX_TOKENS] + ending for text in texts]
        order = sorted(range(len(rows)), key=lambda i: len(rows[i]))  # similar lengths together, less padding
        # The instructions are the same for all sentences, so they are computed once and reused.
        prefix = torch.tensor([encode(before)], device=DEVICE)
        cache, width = None, prefix.shape[1]
        with torch.inference_mode():
            for start in range(0, len(order), self.batch):
                index = order[start:start + self.batch]
                if cache is None or len(index) != self.batch:
                    cache = DynamicCache(config=self.model.config)
                    self.model.model(input_ids=prefix, past_key_values=cache, use_cache=True)
                    cache.batch_repeat_interleave(len(index))
                longest = max(len(rows[i]) for i in index)
                ids = torch.tensor([rows[i] + [0] * (longest - len(rows[i])) for i in index], device=DEVICE)
                mask = torch.tensor([[1] * (width + len(rows[i])) + [0] * (longest - len(rows[i])) for i in index],
                                    device=DEVICE)
                positions = torch.arange(width, width + longest, device=DEVICE).unsqueeze(0).expand(len(index), -1)
                hidden = self.model.model(input_ids=ids, attention_mask=mask, position_ids=positions,
                                          past_key_values=cache, use_cache=True).last_hidden_state
                last = torch.tensor([len(rows[i]) - 1 for i in index], device=DEVICE)
                logits = self.model.lm_head(hidden[torch.arange(len(index), device=DEVICE), last]).float()
                both = torch.softmax(logits, dim=-1)[:, [yes, no]]
                yield index, torch.softmax(logits[:, [yes, no]], dim=-1)[:, 0].tolist(), both.sum(dim=1).tolist()
                cache.crop(-longest)  # forget the sentences, keep the instructions


def pilot(teacher: Teacher, key: str, kinds: list[dict], source: Path) -> None:
    decided = read(source)
    report, started = {"teacher": key, "types": {}}, time.time()
    for kind in kinds:
        part = [r for r in decided if r["labels"].get(kind["id"]) is not None]
        if not part:
            continue
        answers = {}
        for lang in TEXTS:
            answers[lang] = np.zeros(len(part))
            for index, p, _ in teacher.probabilities(kind, lang, [r["text"] for r in part]):
                answers[lang][index] = p
        said = (answers["cs"] >= 0.5) & (answers["en"] >= 0.5)
        person = np.array([r["labels"][kind["id"]] for r in part])
        report["types"][kind["id"]] = {
            "sentences": len(part), "person_yes": int(person.sum()), "teacher_yes": int(said.sum()),
            "both_yes": int((said & person).sum()), "same_answer": int((said == person).sum()),
            "variants_agree": int(((answers["cs"] >= 0.5) == (answers["en"] >= 0.5)).sum())}
    report["seconds"] = round(time.time() - started, 1)
    print(json.dumps(report, indent=1))


def label(teacher: Teacher, key: str, kinds: list[dict], source: Path) -> None:
    sentences = [r | {"id": str(i)} for i, r in enumerate(read(source))]
    out = ROOT / "work" / "labels" / key / source.stem
    out.mkdir(parents=True, exist_ok=True)
    answers = {lang: {} for lang in TEXTS}
    for lang in TEXTS:
        for kind in kinds:
            path = out / f"{lang}-{kind['id']}.jsonl"
            if path.exists():  # an interrupted run can leave half a line
                text = path.read_text(encoding="utf-8")
                path.write_text(text[:text.rfind("\n") + 1], encoding="utf-8", newline="\n")
            done = {r["id"] for r in read(path)}
            wanted = sentences
            if lang == "en":
                wanted = [s for s in sentences if answers["cs"][kind["id"]][s["id"]] >= ASK_AGAIN]
            wanted = [s for s in wanted if s["id"] not in done]
            print(f"{path.name}: {len(wanted)} to do, {len(done)} done", flush=True)
            started, count, told = time.time(), 0, 0.0
            with path.open("a", encoding="utf-8", newline="\n") as file:
                for index, p, share in teacher.probabilities(kind, lang, [s["text"] for s in wanted]):
                    for i, value, s in zip(index, p, share):
                        file.write(json.dumps({"id": wanted[i]["id"], "p": round(value, 4), "share": round(s, 3)}) + "\n")
                    file.flush()
                    count += len(index)
                    if time.time() - told > 30:
                        told = time.time()
                        rate = count / max(told - started, 1e-9)
                        print(f"  {count}/{len(wanted)}, {rate:.0f} per second, short sentences go first", flush=True)
            answers[lang][kind["id"]] = {r["id"]: r["p"] for r in read(path)}

    def resolve(i: str, t: str) -> bool | None:
        said = [a[t][i] >= 0.5 for a in answers.values() if i in a[t]]
        return said[0] if all(s == said[0] for s in said) else None

    target = DATA / "extra" / f"{source.stem}.jsonl"
    target.parent.mkdir(exist_ok=True)
    with target.open("w", encoding="utf-8", newline="\n") as file:
        for s in sentences:
            row = {k: s[k] for k in ("text", "lang", "group") if k in s} | {"labels": {k["id"]: resolve(s["id"], k["id"]) for k in kinds}}
            file.write(json.dumps(row, ensure_ascii=False) + "\n")
    print(f"{len(sentences)} labeled sentences in {target}")


def main() -> None:
    key, source = option("teacher", "14b"), Path(option("input", ""))
    if len(sys.argv) < 2 or sys.argv[1] not in ("pilot", "label") or key not in TEACHERS or not source.is_file():
        raise SystemExit(__doc__)
    kinds = yaml.safe_load((ROOT / "types.yaml").read_text(encoding="utf-8"))["types"]
    (pilot if sys.argv[1] == "pilot" else label)(Teacher(key), key, kinds, source)


if __name__ == "__main__":
    main()
