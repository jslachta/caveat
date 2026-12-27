# Testovací sada a vyhodnocení

`Caveat.Eval` měří zvlášť kvalitu extrakce (čtení obrázku a návrh bloků) a zvlášť klasifikátor.

- `eval/dataset/` je místo pro vaši vlastní sadu. Příspěvky bývají od skutečných lidí, proto je adresář v `.gitignore` a do repozitáře nepatří.
- `eval/examples/` jsou syntetické vzorky. Ukazují formát a slouží k ověření, že nástroj počítá správně.

## Spuštění

Z kořene repozitáře:

```bash
dotnet run --project Caveat.Eval
```

Jiný adresář se sadou se předá jako argument:

```bash
dotnet run --project Caveat.Eval -- eval/examples
```

| Přepínač | Význam | Výchozí |
|---|---|---|
| `--tessdata <adresář>` | jazyková data pro OCR | `Caveat.App/tessdata/fast` |
| `--tesseract <program>` | program Tesseract | `tesseract` |
| `--refresh-ocr` | znovu přečíst všechny obrázky, i když už mají uložený výstup OCR | vypnuto |
| `--classifier rules\|llm\|encoder` | měřený klasifikátor: pevná pravidla, LLM, nebo encoder s hlavami z aplikace | `rules` |
| `--encoder <adresář>` | model pro `--classifier encoder`: `encoder.int8.onnx`, `sentencepiece.bpe.model` a `heads.json`; měří se všechny hlavy | `Caveat.App/Resources/Raw/encoder` |
| `--model <soubor.gguf>` | model pro `--classifier llm`; musí už být na disku, nástroj nic nestahuje | žádný |
| `--prompts <adresář>` | jiné zadání pro LLM místo vestavěného | vestavěné |
| `--label <vstup.jsonl> <výstup.jsonl>` | místo měření projde věty ze souboru a zapíše, co klasifikátor našel | vypnuto |
| `--verbose` | u každého vzorku vypíše nalezené pasáže, čas a u LLM i počty tokenů a surovou odpověď modelu | vypnuto |
| `--full-prompt` | LLM vyhodnotí pro každý vzorek celé zadání znovu; pomalé, slouží jen ke kontrole, že zrychlená cesta odpovídá stejně | vypnuto |

Měření LLM klasifikátoru nad sadou:

```bash
dotnet run --project Caveat.Eval -- --classifier llm --model cesta/k/Qwen3-4B-Q4_K_M.gguf
```

Návratový kód je 0, při chybném použití 1 a při problémech v sadě 2 (vypíšou se na konci).

## OCR

Aplikace čte text knihovnou Tesseract. Ta na počítači neběží, proto nástroj volá nainstalovaný program `tesseract` (verze 5) se stejnými jazykovými daty, jaká se přibalují do aplikace. Adresář `Caveat.App/tessdata/fast` vznikne při prvním sestavení aplikace.

Výstup OCR se uloží vedle obrázku jako `<název>.tsv` a příště se použije znovu. Po změně jazykových dat nebo verze Tesseractu spusťte nástroj s `--refresh-ocr`.

Výsledky se mohou mírně lišit od telefonu (jiná verze knihovny, jiné dekódování obrázku).

## Formát vzorku

Jeden vzorek je jeden soubor JSON, volitelně s obrázkem ve stejném adresáři. Komentáře `//` jsou povolené.

```json
{
  "image": "0001.png",
  "language": "cs",
  "text": "Buď zakročíme hned, nebo je všechno ztraceno.\nDruhý odstavec.",
  "unreadable": null,
  "findings": [
    { "type": "false-dilemma", "quote": "Buď zakročíme hned, nebo je všechno ztraceno" }
  ]
}
```

| Pole | Význam |
|---|---|
| `image` | Název souboru se screenshotem (PNG nebo JPEG). Nepovinné; bez něj se měří jen klasifikátor. |
| `language` | Jazyk příspěvku, `cs` nebo `en`. |
| `text` | Správný text příspěvku, tedy to, co má uživatel po výběru bloků dostat. Odstavce odděluje `\n`. |
| `unreadable` | `null`, nebo očekávané selhání extrakce: `NoText`, `LowConfidence`, `UnreadableImage`. U takového vzorku se `text` a `findings` nepoužijí. |
| `findings` | Očekávané nálezy. `type` je typ bez předpony klasifikátoru (`false-dilemma`, `labeling`, `appeal-to-fear`), `quote` je doslovná pasáž z pole `text`. |

Citace, která se v `text` doslova nenajde, je chyba sady.

## Co se měří

### Extrakce (vzorky s obrázkem)

- **Výsledek**: jestli se obrázek přečetl, nebo selhal s očekávaným důvodem.
- **CER předvýběru**: chybovost znaků textu, který uživatel dostane, když předvybrané bloky jen potvrdí.
- **CER nejlepšího výběru**: chybovost nejlepší možné kombinace bloků. Ukazuje, co dovolí samotné čtení a dělení na bloky.
- **Klepnutí**: kolik bloků musí uživatel přidat nebo odebrat, aby se z předvýběru dostal k nejlepšímu výběru.

CER (character error rate) je počet vložených, smazaných a zaměněných znaků dělený délkou správného textu. Rozdíly v mezerách a zalomení řádků se nepočítají.

### Klasifikace (všechny čitelné vzorky)

Klasifikátor se pouští nad správným textem ze sady, ne nad výstupem OCR, aby se chyby čtení nepromítly do jeho čísel.

Předpovězený nález je zásah, když má stejný typ jako očekávaný a pasáže se překrývají aspoň v polovině té kratší. Typy se porovnávají podle id z `training/types.yaml`; starší id (`false-dilemma`, `labeling`, `appeal-to-fear`) se na ně převádějí. Pro každý typ se vypíše počet zásahů (TP), planých nálezů (FP), minutých nálezů (FN), přesnost a úplnost.

### Formát 2: věty (`"format": 2`)

Příklad je `eval/examples/text-cs-sentences-v2.json`. Nástroj čte `stratum` (skupina vzorků, za kterou se počítá zvlášť: `natural`, `thread`, `targeted` nebo `hard`), `annotation`, `blind` (označeno dřív, než byl vidět výstup modelu), `text` a `sentences`; ostatní pole se nečtou. Kontroluje, že věty spojené mezerou nebo novým řádkem dají přesně `text`, že typy jsou id z `training/types.yaml` a štítky jen `yes`, `unsure` nebo `no`.

Hodnotí se jen vzorky s datem anotace a `blind: true`. Ostatní se jen spočítají ve výpisu.

Věta je vystřelená pro typ, když ji překrývá nález toho typu. Id klasifikátoru pravidel se převádějí na id z `types.yaml` (`labeling` → `name_calling`, `appeal-to-fear` → `fear_appeal`). Pro každou vrstvu a typ se vypíše:

- počty vět `yes` a `unsure`, vystřelených vět a vystřelení na 100 vět,
- TP, FP a FN, přesnost s 95% Wilsonovým intervalem a úplnost, když se `unsure` počítá jako `no`,
- přesnost a úplnost, když se `unsure` počítá jako `yes`.

## Syntetické příklady

Screenshoty v `eval/examples/` nemají obrázek, jen ručně napsaný výstup OCR (`.tsv`), takže fungují i bez nainstalovaného Tesseractu. Očekávaný výstup nástroje nad nimi:

- extrakce: výsledek správně 3/3, průměrný CER předvýběru 23,2 %, nejlepšího výběru 1,1 %, předvýběr beze změny 1/2, průměrně 0,50 klepnutí,
- klasifikace pravidly: `false_dilemma` 2/0/0, `name_calling` 1/0/1, `fear_appeal` 1/2/0 (TP/FP/FN), celkem přesnost 66,7 % a úplnost 80,0 %,
- klasifikace encoderem z aplikace (`--classifier encoder`): `false_dilemma` 2/1/0, `name_calling` 1/0/1, `fear_appeal` 1/0/0, `urgency` 0/2/0, celkem přesnost 57,1 % a úplnost 80,0 %,
- věty pravidly (formát 2, `text-cs-sentences-v2.json`, vrstva `natural`, 4 věty): `false_dilemma` 1/0/0, `name_calling` 1/0/1, `fear_appeal` 1/1/0 (TP/FP/FN, `unsure` jako `no`); s `unsure` jako `yes` má `fear_appeal` přesnost 100 %.
