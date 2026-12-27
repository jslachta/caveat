# Jak to funguje

Pro programátory, kteří strojové učení neznají. Matematika tu není žádná, jen sčítání a násobení.

## Od věty k upozornění

Vezměme větu „Ti pokrytci z radnice nám budou kázat o šetření.“

### 1. Text se rozdělí na věty

Každá věta se hodnotí zvlášť ([`SentenceSplitter`](../Caveat.Core/Evaluation/SentenceSplitter.cs)). U obrázku se text nejdřív přečte knihovnou Tesseract a uživatel vybere, které bloky jsou příspěvek.

### 2. Věta se rozdělí na tokeny

Síť neumí číst písmena, jen čísla. **Tokenizer** ([`XlmRobertaTokenizer`](../Caveat.Core/Encoder/XlmRobertaTokenizer.cs)) větu rozseká na kousky ze svého slovníku a každý nahradí pořadovým číslem:

```
Ti | po kryt ci | z | rad nice | nám | budou | k ázat | o | šet ření | .
```

Slovník patří k jedné konkrétní síti. S jiným by čísla znamenala jiná slova.

### 3. Encoder udělá z věty 384 čísel

**Encoder** ([`SentenceEncoder`](../Caveat.Core/Encoder/SentenceEncoder.cs)) je neuronová síť, soubor `encoder.int8.onnx`. Dovnitř jdou čísla tokenů, ven 384 čísel, kterým se říká **vektor**. Jednotlivá čísla nic srozumitelného neznamenají. Důležité je, že věty s podobným významem mají vektory blízko sebe.

Tohle jsme netrénovali od nuly. Vzali jsme hotovou síť MiniLM, která už umí zhruba padesát jazyků, a jen ji doladili.

### 4. Hlava dá skóre

Pro každou techniku je jedna **hlava** ([`Head`](../Caveat.Core/Encoder/EncoderHeads.cs)). Je to nejjednodušší možný model: 384 vah a jedna konstanta. Každé číslo vektoru se vynásobí svou vahou, vše se sečte a výsledek se zmáčkne mezi 0 a 1:

```csharp
var sum = Bias;
for (var d = 0; d < vector.Length; d++)
{
    sum += Weights[d] * vector[d];
}
return 1f / (1f + MathF.Exp(-sum));
```

### 5. Práh rozhodne

| Technika | Skóre naší věty | Práh | Upozornit |
|---|---|---|---|
| falešné dilema | 0,238 | 0,885 | ne |
| **nálepkování** | **0,941** | 0,906 | **ano** |
| apel na strach | 0,261 | 0,897 | ne |
| umělá naléhavost | 0,200 | vypnuto | ne |

**Váhy se model naučil, práh nastavil člověk.** Zvolili jsme ho tak, aby při zkoušení byla aspoň čtyři z pěti upozornění podle štítků správná. Každá technika má jiný, skóre se mezi nimi nedají srovnávat. Na umělou naléhavost bylo příkladů příliš málo, proto je vypnutá.

Skóre není pravděpodobnost. Že je vysoké, neznamená, že je to jisté. [Příklady](kde-to-selhava.md#3-upozornění-bez-důvodu).

### 6. Zobrazí se nález

Název a vysvětlení jsou pevné texty podle techniky, model žádný text nepíše. Nález, který zasahuje do slova přečteného z obrázku nejistě, se zahodí ([`PostEvaluator`](../Caveat.Core/Evaluation/PostEvaluator.cs)).

### 7. Na požádání i věty těsně pod prahem

Pod výsledkem je tlačítko **Co bylo těsně pod hranicí**. Ukáže věty, kterým do prahu chybělo nejvýš 0,10. Práh je jen čára, kterou někdo nakreslil, a tady je vidět, co leží hned za ní.

- **Schované je to schválně.** Kdo by ty věty viděl hned, četl by příspěvek podezíravěji, než je důvod.
- **Nejsou to upozornění.** Nemají výstražnou barvu a místo čísla stojí jen „blízko“ nebo „velmi blízko hranice“, protože skóre není pravděpodobnost.
- **Model se tu může mýlit oběma směry.** Na českých větách z korpusů měla podle štítků techniku zhruba polovina z nich ([čísla](benchmark.md#věty-těsně-pod-prahem)).

## Jak se model učil

### Věty

12 000 vět: 6 836 z parlamentních projevů (ParlaMint, česky a anglicky) a 5 164 z českých novinových článků (korpus Masarykovy univerzity). Vybrali jsme je ze 48 245 označených. Technik je v běžném textu málo, proto se vzaly všechny věty, u kterých byla aspoň nějaká pochybnost, a z ostatních jen část.

### Štítky

Ke každé větě musí někdo říct, které techniky v ní jsou. Udělal to velký jazykový model Qwen3-14B. Dostal [definici](../training/types.yaml) a větu bez informace, odkud je, a odpověděl ano, nebo ne. Kde to nebylo jasné ne, dostal otázku ještě jednou anglicky. Příkladem techniky je jen věta, u které řekl dvakrát ano. Kde si odporoval, tam se věta pro tu techniku nepoužila.

Malý model se tak učí napodobovat velké. Říká se tomu **destilace**: velký se do telefonu nevejde, malý ho v jedné úzké věci zastoupí. Převezme přitom i jeho chyby.

### Trénink

Model dostane několik vět, tipne skóre a porovná se štítky. Všechny váhy se kousek posunou tím směrem, který by chybu zmenšil. To se opakuje, dokud všechny věty neprojde třikrát. Celé je to v [`training/model.py`](../training/model.py).

### Zkouška

Zkoušet model na větách, které viděl, nemá smysl, pamatuje si je. Proto **křížová validace**: věty se rozdělí na pět dílů, model se pětkrát natrénuje na čtyřech a vyzkouší na pátém. Věty z jednoho projevu jsou vždy ve stejném díle. Teprve pak se natrénuje výsledný model na všem.

### Zmenšení do telefonu

- **Kvantizace:** váhy se uloží jako celá čísla o 8 bitech místo desetinných o 32.
- **Kratší slovník:** vyřadili jsme kousky slov v písmech, která aplikace nepotřebuje.

Vyjde soubor o 60 MB. V aplikaci ho spouští knihovna ONNX Runtime. Testy hlídají, že C# spočítá stejná čísla jako Python.

## Co je kde

| Adresář | Obsah |
|---|---|
| `Caveat.Core` | celé hodnocení, čistá .NET knihovna bez závislosti na telefonu |
| `Caveat.Core/Extraction` | z obrázku nebo vloženého textu udělá příspěvek |
| `Caveat.Core/Evaluation` | rozhraní klasifikátoru, dělení na věty, pevná pravidla a výběr nálezů k zobrazení |
| `Caveat.Core/Encoder` | malý model: tokenizer, síť, hlavy a prahy |
| `Caveat.App` | aplikace (.NET MAUI): obrazovky, čtení obrázků, model v `Resources/Raw/encoder` |
| `Caveat.Core.Tests` | testy |
| `Caveat.Eval` | nástroj pro měření na počítači; umí i velký jazykový model |
| `training` | věty, štítky, trénink a export |
| `benchmark` | skóre a výpočet čísel do [benchmarku](benchmark.md) |
| `eval` | formát zkušebních příspěvků a vymyšlené příklady |

## Zásady aplikace

- Vše běží v telefonu. Aplikace nemá oprávnění k síti ani k úložišti, takže nic odeslat nemůže.
- Signály, ne verdikty. Žádné skóre důvěryhodnosti.
- Žádný „zelený“ stav. Bez nálezu neznamená v pořádku.
- Raději méně upozornění, která obstojí.

## Kam dál

[Proč to nemá jednoduché řešení](proc-to-nema-jednoduche-reseni.md) · [Výměna klasifikátoru](vymena-klasifikatoru.md) · [Výměna encoderu](vymena-encoderu.md) · [Trénink](../training/README.md)
