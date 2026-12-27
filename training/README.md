# Trénink modelu

Skripty udělají z označených vět soubory, které čte aplikace. Znalost strojového učení k tomu není potřeba, stačí Python a trpělivost.

| Krok | Co dělá | Karta A100 | Procesor |
|---|---|---|---|
| `0_label.py` | jazykový model označí věty; štítky už tu jsou, takže jen pro vlastní věty | 33 minut | nemá smysl |
| `1_prepare.py` | vybere věty k tréninku a stáhne encoder | minuty | minuty |
| `2_evaluate.py` | změří, jak dobře trénink funguje: pětkrát natrénuje model na čtyřech pětinách vět a vyzkouší ho na zbylé | 16 minut | asi 9 hodin |
| `3_train.py` | natrénuje výsledný model na všech větách | 4 minuty | asi 2 hodiny |
| `4_export.py` | převede model do formátu pro telefon, zmenší ho a nastaví prahy | – | minuty |
| `5_compare.py` | porovná nový model s tím v aplikaci | – | minuty |

Časy na kartě jsou změřené. Časy na procesoru jsou odhad: 386 a 97 minut trvalo na 16 vláknech 8 975 vět, teď je jich 12 000.

**Chcete přidat vlastní věty?** Celý postup včetně pronájmu karty je v návodu [Přidejte data a změřte změnu](../docs/pridejte-data.md).

## Nejdřív nanečisto

Potřebujete [uv](https://docs.astral.sh/uv/) a .NET. Příkazy se spouštějí v adresáři `training/`:

```
uv sync
uv run python 1_prepare.py --smoke
uv run python 2_evaluate.py --smoke
uv run python 3_train.py --smoke
uv run python 5_compare.py --smoke
uv run python 4_export.py --smoke
dotnet run --project ../Caveat.Eval -- ../eval/examples --classifier encoder --encoder work/smoke/model
```

`--smoke` projde celou cestu během několika minut na zlomku vět. Stáhne při tom encoder (asi 0,5 GB). Ověří jen to, že skripty fungují: **takový model je k ničemu** a do aplikace se nedá nainstalovat.

## Naostro

1. Doplňte věty z korpusu MUNI. Jejich texty tu být nesmí, jsou tu jen naše štítky. Postup je na začátku souboru `fill_muni.py`. Bez nich jde trénovat s `1_prepare.py --without-muni`, výsledek jsme ale neměřili.
2. Spusťte stejné skripty bez `--smoke`.
3. Přečtěte si `work/full/evaluation.json` a `work/full/export.json`. Rozhodují řádky `real_czech`. `5_compare.py` řekne, jestli je nový model lepší než ten v aplikaci.
4. `4_export.py --install` zkopíruje model do aplikace a referenční hodnoty pro testy. Pak pusťte testy .NET.

Přerušený trénink stačí spustit znovu stejným příkazem, naváže tam, kde skončil.

**Grafická karta:** s verzí PyTorch pro CUDA ji skripty použijí samy. Takhle vznikl i model v aplikaci.

## Soubory

- `types.yaml`: definice technik a příklady. Podle nich se značkovalo.
- `encoders.yaml`: encodery, ze kterých jde vyjít, a jak se s nimi zachází. Jak přidat jiný, popisuje [`docs/vymena-encoderu.md`](../docs/vymena-encoderu.md).
- `model.py`: síť a tréninková smyčka. Nastavení tréninku je nahoře.
- `punctuation.py`: varianty interpunkce, aby se model neučil vykřičník místo slov.
- `vocabulary.py`: vyřazení slovníku pro jiná písma.
- `data/`: věty, odpovědi jazykového modelu a jejich [licence](data/LICENSE.md). `answers` jsou pravděpodobnosti odpovědi ano: první na českou otázku, druhá na anglickou, pokud padla.

## Co je dobré vědět

**Model v aplikaci nevznikne přesně znovu.** Dva tréninky se stejným nastavením dávají podobné, ne stejné modely. O kolik se liší, jsme u tohoto modelu neměřili.

**Čísla jsou přepočtená.** K tréninku se vybralo víc vět s technikou, než jich v běžném textu je. Každá věta bez techniky proto při měření a nastavení prahů zastupuje několik podobných (`weight`). Bez toho by přesnost vypadala lépe, než je.

**Skóre jsou změkčená.** Natrénovaný model si je skoro vždy jistý a jeho skóre se tlačí těsně pod 1. `4_export.py` je roztáhne, aby šel práh rozumně zapsat. Pořadí vět se nemění.

**Slovník je zmenšený.** Slovník encoderu pokrývá přes sto jazyků a tvoří většinu souboru. Zůstaly položky s českými, anglickými, slovenskými a německými písmeny, interpunkcí a emoji: 98 814 z 250 002. Soubor se zmenšil ze 118 na 60 MB a na 2 000 větách se nezměnilo žádné rozhodnutí. Převod na osmibitová čísla před tím změnil 93 rozhodnutí, hlavně u vět blízko prahu. Text v cyrilici, řečtině a jiných písmech model nepřečte.
