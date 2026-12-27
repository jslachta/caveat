# Přidejte data a změřte změnu

Model jde učit dál. Tady je celý postup: přidat vlastní označené věty, natrénovat nový model a zjistit, jestli je lepší než ten v aplikaci. **Může vyjít, že není.** I to je výsledek.

Instalace a zkouška nanečisto jsou v [`training/README.md`](../training/README.md). Všechny příkazy se spouštějí v adresáři `training/`.

## 1. Připravte věty

Vytvořte soubor, třeba `data/extra/moje.jsonl`. Na každém řádku je jedna věta:

```json
{"text": "Sdílejte, než to smažou!", "lang": "cs", "labels": {"urgency": true, "name_calling": false}, "group": "clanek-1"}
{"text": "Hlasování končí v pátek ve 14 hodin.", "lang": "cs", "labels": {"urgency": false}, "group": "clanek-1"}
```

- `labels`: `true` technika tam je, `false` není. Co neuvedete, to se u věty nepoužije. Názvy jsou v [`types.yaml`](../training/types.yaml): `false_dilemma`, `name_calling`, `fear_appeal`, `urgency`.
- `group` je nepovinná. Dejte stejnou všem větám z jednoho článku nebo projevu, jinak bude měření lepší než skutečnost.
- **Přidejte i věty bez techniky**, hlavně ty, které zní podobně. Bez nich se model naučí jen slova.
- Řiďte se definicemi v `types.yaml`. S jinou definicí se nový model bude od starého lišit názorem, ne kvalitou.

Adresář `data/extra/` git ignoruje. Než věty zveřejníte, zkontrolujte jejich licenci. Příspěvky skutečných lidí nezveřejňujte vůbec.

### Označit ručně, nebo modelem

Ručně jde označit stovky vět. Na tisíce se hodí jazykový model. Vstup je stejný soubor bez `labels`, uložený jinde než v `data/extra/`:

```
uv run python 0_label.py label --input=vety.jsonl
```

Výsledek se uloží do `data/extra/`. Skript použije Qwen3-14B, stejný model a stejné otázky, z jakých vznikly štítky v repozitáři. Potřebuje grafickou kartu s pamětí aspoň 40 GB, menší `--teacher=4b` asi 12 GB. Ta čísla jsou odhad z velikosti modelů, měřili jsme jen na kartě s 80 GB.

Nejdřív si ověřte, jestli s modelem souhlasíte. Označte sami pár desítek vět (i s `labels`) a spusťte `0_label.py pilot --input=moje-rozhodnuti.jsonl`. Vypíše, kolikrát se s vámi shodl. [Nám to u sporných vět vyšlo jen o něco lépe než házení mincí](benchmark.md#člověk-proti-modelům).

Kdo štítky vyrobí jiným modelem, ať si přečte jeho podmínky. Některé zakazují trénovat na výstupech další modely.

## 2. Natrénujte a porovnejte

```
uv run python fill_muni.py <adresář s korpusem>
uv run python 1_prepare.py
uv run python 2_evaluate.py
uv run python 5_compare.py
```

První řádek doplní texty korpusu MUNI, které tu být nesmí. Kde je vzít, je napsané na začátku skriptu.

`5_compare.py` porovná nový model s tím v aplikaci na stejných větách. Ani jeden z nich je při tréninku neviděl. Vypíše řádky dvojího druhu:

- **ours**: věty z repozitáře. Nezhoršilo se to, co už fungovalo?
- **yours**: vaše věty. Naučil se model, co jste mu chtěli ukázat?

Na konci řádku je závěr:

| Závěr | Co znamená |
|---|---|
| `better`, `worse` | Rozdíl je větší, než by se dalo čekat od náhodného výběru vět. |
| `no proven change` | Rozdíl může být náhoda. |
| `too few sentences…` | Vět s technikou je méně než 50. Neříká to nic, přidejte další. |

Dva tréninky na stejných datech dají dva různé modely. Malému rozdílu proto nevěřte ani tehdy, když u něj stojí `better`, a trénink raději zopakujte.

A pozor: „správně“ tu znamená podle štítků. Jestli je model užitečnější pro lidi, ukážou až [vlastní příspěvky](../eval/README.md), které označil člověk.

## 3. Dejte model do aplikace

```
uv run python 3_train.py
uv run python 4_export.py --install
uv run python 5_compare.py --save
dotnet test --project ../Caveat.Core.Tests/Caveat.Core.Tests.csproj
```

`--install` přepíše model v aplikaci a spočítá nové prahy. `--save` uloží skóre nového modelu, takže se příště bude porovnávat s ním. Čísla v [benchmarku](benchmark.md) a v [kartě modelu](../MODEL_CARD.md) pak už neplatí.

## Umělá naléhavost čeká na data

Aplikace ji má připravenou, ale **je vypnutá**. Ve 48 245 větách z parlamentu a novin jich jazykový model našel jen 29. Z toho se nedá model naučit ani změřit. Na sociálních sítích bude naléhavost nejspíš častější („sdílejte, než to smažou“), to jsme ale neměřili.

Jak ji zapnout:

1. Přidejte aspoň 50 českých vět s naléhavostí, raději několik stovek, a k nim věty bez ní.
2. V `types.yaml` změňte u `urgency` hodnotu `status: candidate` na `status: active`.
3. Projděte kroky 2 a 3 nahoře.

Práh se spočítá i z vašich vět. Když budou ručně vybrané, bude naléhavost vypadat častější, než je, a aplikace upozorní víckrát neprávem. Lepší je označit všechny věty z náhodně vybraných příspěvků.

## Pronajatá grafická karta

Bez karty trvá měření a trénink mnoho hodin. Kartu si jde pronajmout na hodiny. Nám značení všech vět, měření a trénink trvaly 53 minut na kartě NVIDIA A100 (80 GB) za 2,21 dolaru za hodinu. K tomu připočtěte přípravu, stahování modelů a zkoušky.

1. Pronajměte počítač s Linuxem, kartou NVIDIA a přístupem přes SSH. Disk zvolte aspoň 60 GB, na zkoušení více jazykových modelů 140 GB. Nám první, menší disk nestačil.
2. Vypněte automatické dobíjení kreditu.
3. Nahrajte repozitář i se souborem `data/muni/sentences.jsonl` a se svými větami.
4. Nainstalujte `uv`, spusťte `uv sync` a ověřte, že je karta vidět: `uv run python -c "import torch; print(torch.cuda.is_available())"` musí vypsat `True`.
5. Spusťte `0_label.py`, `1_prepare.py`, `2_evaluate.py` a `3_train.py`. Přerušený běh naváže, když příkaz zopakujete.
6. Stáhněte `data/extra/` a `work/full/`. Kroky `4_export.py` a `5_compare.py` pusťte u sebe, potřebují .NET a kartu ne.
7. **Počítač smažte, nestačí ho zastavit.** Za disk zastaveného počítače se obvykle platí dál.

Na cizí počítač nepatří příspěvky skutečných lidí ani nic soukromého.
