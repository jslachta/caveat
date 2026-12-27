# Jak dobře to funguje

Krátce:

- Model pozná techniky lépe než jednoduché metody, spolehlivý ale není. Nejhůř mu jde apel na strach.
- Na skutečných příspěvcích našel čtvrtinu nálepkování. Když upozornil, měl většinou pravdu. Příspěvků je ale málo, takže jsou to hrubá čísla.
- Hlavní potíž není v modelu. **Na tom, co je nálepkování, se s člověkem neshodne ani velký jazykový model, který připravil data. Neshodne se ani sám se sebou, když se ho zeptáte jiným jazykem.**

Všechna čísla jsou v [`benchmark/results.json`](../benchmark/results.json). Jak vznikla, je [na konci](#jak-čísla-vznikla).

## Jak číst tabulky

- **Kladná věta** je věta, ve které podle štítku technika je.
- **Přesnost**: kolik upozornění bylo oprávněných. **Úplnost**: kolik kladných vět se našlo.
- **Průměrná přesnost** (sloupce TF-IDF a Model) shrnuje obojí do jednoho čísla od 0 do 1. Říká, jak dobře metoda řadí kladné věty před ostatní. Sloupec **Náhoda** ukazuje, kolik by dostalo hádání.
- **Rozmezí v závorce** je 95% interval. Čím méně vět, tím je širší. Skutečná hodnota může ležet kdekoliv v něm.
- **Úplnost při přesnosti 0,80**: kolik vět se najde, když chceme, aby aspoň čtyři z pěti upozornění byla oprávněná. Hranice se hledala na stejných větách, na kterých se měří, takže je číslo mírně optimistické.

## 1. Model proti jednodušším metodám

Měří se křížovou validací: model se pětkrát natrénuje na čtyřech pětinách vět a vyzkouší na zbylé pětině. Věty z jednoho projevu nebo článku jsou vždy na stejné straně.

**Správná odpověď je tu štítek od jazykového modelu Qwen3-14B,** ne názor člověka. Dostal otázku česky a anglicky a technika platí, jen když dvakrát řekl ano. Věty, u kterých si odporoval, se do měření nepočítají, a jsou to právě ty těžké. Tabulky tedy říkají, jak dobře se malý model naučil napodobovat velký. Neříkají, jestli mají pravdu.

- **TF-IDF** je klasická metoda bez neuronové sítě: počítá krátké skupiny písmen a zváží je. Má stejné věty i stejné dělení. Nic jsme na ní neladili, takže by šla nejspíš o něco zlepšit.
- **Model** je ten z aplikace (doladěný MiniLM).

Techniky jsou v běžném textu vzácné, nálepkování je zhruba v každé padesáté větě. Trénovalo se na výběru, kde jsou častější. Čísla jsou proto přepočtená na skutečnou četnost.

### České věty

Parlamentní projevy a novinové články.

| Technika | Kladných vět | Náhoda | TF-IDF | Model | Úplnost při přesnosti 0,80: TF-IDF | Model |
|---|---|---|---|---|---|---|
| falešné dilema | 204 z 9 635 | 0,005 | 0,32 (0,25 až 0,40) | **0,45** (0,36 až 0,55) | 13 % | 19 % |
| nálepkování | 801 z 8 343 | 0,022 | 0,23 (0,19 až 0,27) | **0,52** (0,47 až 0,57) | 3 % | 18 % |
| apel na strach | 417 z 9 507 | 0,011 | 0,15 (0,12 až 0,20) | **0,36** (0,30 až 0,42) | 1 % | 9 % |
| naléhavost | 25 z 9 827 | 0,001 | 0,02 (0,00 až 0,12) | **0,23** (0,09 až 0,42) | 0 % | 8 % |

U všech technik je model lepší než TF-IDF a celý interval rozdílu je nad nulou. U naléhavosti je ale jen 25 kladných vět. Na to se nedá spolehnout, a proto je **v aplikaci vypnutá**.

### Anglické věty

Jen britský parlament a málo kladných vět, takže jen pro představu.

| Technika | Kladných vět | Náhoda | TF-IDF | Model | Úplnost při přesnosti 0,80: TF-IDF | Model |
|---|---|---|---|---|---|---|
| falešné dilema | 27 z 2 102 | 0,003 | 0,02 (0,01 až 0,11) | **0,22** (0,10 až 0,44) | 0 % | 7 % |
| nálepkování | 49 z 2 044 | 0,005 | 0,02 (0,01 až 0,03) | **0,48** (0,34 až 0,63) | 0 % | 33 % |
| apel na strach | 57 z 2 058 | 0,006 | 0,06 (0,03 až 0,14) | **0,25** (0,15 až 0,39) | 2 % | 9 % |
| naléhavost | 4 z 2 138 | 0,000 | 0,00 (0,00 až 0,00) | **0,06** (0,00 až 0,50) | 0 % | 0 % |

### Věty těsně pod prahem

Aplikace je ukáže, jen když si o to uživatel řekne. Na českých větách, znovu přepočteno na skutečnou četnost, leží nejvýš 0,10 pod prahem některé techniky 1,5 % vět. Kolik z nich techniku podle štítků opravdu má:

| Technika | Vět těsně pod prahem | Z toho se štítkem | Kladných | Podíl po přepočtu |
|---|---|---|---|---|
| falešné dilema | 56 | 47 | 35 | 47 % |
| nálepkování | 273 | 198 | 160 | 63 % |
| apel na strach | 103 | 86 | 60 | 42 % |

„Se štítkem“ jsou věty, u kterých si jazykový model neodporoval. Podíl se počítá jen z nich.

### Pevná pravidla

Slovní vzory jen řeknou ano, nebo ne. Měřeno na všech označených českých větách:

| Technika | Upozornění | Z toho správně | Kolik kladných vět našla |
|---|---|---|---|
| falešné dilema | 59 | 35, tedy 59 % (47–71) | 17 % (13–23) |
| nálepkování | 43 | 14, tedy 33 % (21–48) | 2 % (1–3) |
| apel na strach | 58 | 13, tedy 22 % (14–35) | 3 % (2–5) |
| naléhavost | 0 | – | 0 % |

## 2. Skutečné příspěvky

50 českých příspěvků a komentářů ze sociální sítě, 125 vět. Označil je jeden člověk dřív, než viděl výstup modelu. Nálepkování v nich našel 32krát.

| Klasifikátor | Upozornění | Správně | Přesnost | Úplnost |
|---|---|---|---|---|
| pravidla | 5 | 5 | 100 % (57–100) | 16 % (7–32) |
| model z aplikace | 12 | 8 | 67 % (39–86) | 25 % (13–42) |
| jazykový model Qwen3-4B | 24 | 18 | 75 % (55–88) | 56 % (39–72) |

- Intervaly přesnosti se překrývají. Z těchto dat nejde říct, který klasifikátor je přesnější.
- Qwen3-4B najde víc, ale má 2,5 GB, čtyřicetkrát víc než náš model. Proto je jen v nástroji `Caveat.Eval`. Jak rychlý by byl v telefonu, jsme neměřili. Větší Qwen3-14B, od kterého jsou štítky, jsme na příspěvcích nezkoušeli.
- Falešné dilema je v sadě 2krát a nenašel ho žádný z nich. Model z aplikace na ně jednou upozornil neprávem. Strach a naléhavost v sadě nejsou, takže o nich nevíme nic.
- Část příspěvků (16 z 50) jsme hledali cíleně, ne náhodně. Podíl nálepkování v sadě tedy neodpovídá běžným diskusím.

**Texty nezveřejňujeme**, jsou to příspěvky skutečných lidí. Tuhle část proto nejde ověřit, jen zopakovat na vlastních příspěvcích. Formát popisuje [`eval/README.md`](../eval/README.md).

## 3. Kde se neshodneme

Tohle je hlavní výsledek projektu.

### Jeden model, dvě otázky

Qwen3-14B posoudil 48 245 vět. Kde česká odpověď nebyla jasné ne, dostal tutéž otázku se stejnou definicí ještě anglicky.

| Technika | Dvakrát ano | Ano jen česky | Ano jen anglicky | Shoda, když aspoň jednou řekl ano |
|---|---|---|---|---|
| falešné dilema | 231 | 237 | 26 | 47 % (42–51) |
| nálepkování | 850 | 1 585 | 28 | 35 % (33–36) |
| apel na strach | 474 | 393 | 42 | 52 % (49–55) |
| naléhavost | 29 | 27 | 8 | 45 % (34–57) |

U nálepkování řekl 1 585krát česky ano a anglicky ne, víckrát než dvakrát ano. Věta ani definice se nezměnily, jen jazyk otázky. Anglicky se neptalo tam, kde česká odpověď byla jasné ne, takže „jen anglicky“ může být ve skutečnosti víc.

### Člověk proti modelům

Autor projektu rozhodl o větách z obou korpusů, které už dřív vypadaly sporně. Na stejné věty odpověděl Qwen ve čtyřech velikostech.

| Model | Nálepkování: stejná odpověď jako člověk | Člověk ne, model ano | Dilema: stejná odpověď | Strach: našel |
|---|---|---|---|---|
| Qwen3-4B | 75 ze 152 | 57 z 82 | 26 z 30 | 5 ze 7 |
| Qwen3-8B | 82 ze 152 | 61 z 82 | 25 z 30 | 6 ze 7 |
| **Qwen3-14B** | 94 ze 152 | 40 z 82 | 23 z 30 | 6 ze 7 |
| Qwen3-32B | 87 ze 152 | 55 z 82 | 27 z 30 | 7 ze 7 |

- **Jsou to samé sporné věty.** Neplyne z nich, jak často se člověk s modelem neshodne na běžném textu.
- U nálepkování se nejlepší z nich s člověkem shodl v 94 větách ze 152. Házení mincí by dalo asi polovinu.
- Větší model nebyl automaticky lepší: Qwen3-32B našel víc toho, co člověk, ale víc toho i přidal. Vybrali jsme proto Qwen3-14B. Rozdíly jsou malé, u dilematu a strachu je vět tak málo, že nedokazují nic.
- Modely často označí prosté obvinění („usvědčený lhář“), přestože ho definice výslovně vylučuje.

### Shodu dvou lidí jsme neměřili

Všechny lidské odpovědi jsou od jednoho člověka, který definici sám schválil. Nevíme, jestli by se s ním shodl někdo jiný. Zkusit si to můžete sami.

## 4. Co se nezkoušelo

- **Víc dat.** Jestli by pomohla, nevíme. Jak přidat vlastní a porovnat model před a po, popisuje [návod](pridejte-data.md).
- **Trénink dvakrát po sobě.** I se stejnými daty vyjde pokaždé trochu jiný model. O kolik, jsme u tohoto modelu neměřili, malým rozdílům proto nevěřte.
- **Naléhavost** s dostatkem příkladů.

## 5. V telefonu

| | |
|---|---|
| Model (síť, slovník, hlavy) | 60,1 + 1,9 + 0,02 MB |
| Instalační soubor (arm64) | 91,1 MB |
| Telefon a verze Androidu | *nezměřeno* |
| Načtení modelu | *nezměřeno* |
| Vyhodnocení 10 vět | *nezměřeno* |
| Paměť po vyhodnocení | *nezměřeno* |

Zmenšení modelu na osmibitová čísla změnilo na 2 000 větách 93 rozhodnutí. Polovina z těch vět je vybraná tak, aby byly blízko prahu. Zkrácení slovníku nezměnilo žádné.

### Jak to změřit

Potřebujete telefon s ladicím režimem USB a program `adb`.

Časy ukazuje jen vývojářské sestavení (Debug). Síť počítá v obou sestaveních stejná knihovna, kód okolo ní ale může být v Debug pomalejší. Paměť měřte na sestavení Release.

1. Připojte telefon a v kořeni repozitáře spusťte `dotnet build Caveat.App -t:Run -f net10.0-android`. Zapněte režim letadlo.
2. Do textového pole vložte prvních 10 řádků souboru [`benchmark/failures.txt`](../benchmark/failures.txt) a klepněte na vyhodnocení.
3. Na obrazovce výsledku je řádek jako `load 0.00 s | 10 sent 000 tok | 000 ms | 0 thr`: načtení modelu, počet vět a tokenů, doba vyhodnocení, počet vláken. Opište ho. Vyhodnocení zopakujte pětkrát a vezměte prostřední hodnotu.
4. Načtení se měří jen jednou za spuštění. Aplikaci ukončete (`adb shell am force-stop eu.slachta.app.caveat`), otevřete ji a změřte znovu, celkem třikrát.
5. Nainstalujte sestavení Release, vyhodnoťte stejný text a hned spusťte `adb shell dumpsys meminfo eu.slachta.app.caveat`. Opište `TOTAL PSS` (v kB).
6. Hodnoty zapište do `phone` v [`benchmark/counts.json`](../benchmark/counts.json) a do tabulky nahoře a spusťte `2_results.py`.

## Jak čísla vznikla

Příkazy se spouštějí v adresáři `training/`.

| Soubor | Příkaz | Poznámka |
|---|---|---|
| `encoder_scores.tsv` | `uv run python 5_compare.py --save` | Skóre z křížové validace (`2_evaluate.py`). Nový trénink dá trochu jiná. |
| `tfidf_scores.tsv`, `rules.tsv` | `uv run python ../benchmark/1_baselines.py` | Jednodušší metody, asi minuta. Potřebuje věty z korpusu MUNI (`fill_muni.py`). |
| `counts.json` | ručně | Počty z dat, která nejde zveřejnit: příspěvky (část 2) a odpovědi člověka (část 3). K tomu časy, velikosti a počty z `4_export.py`. |
| `results.json` | `uv run python ../benchmark/2_results.py` | Všechny podíly a intervaly. Trvá asi minutu a nic nestahuje, takže jde spustit hned. |
| `failures.tsv` | `dotnet run --project ../Caveat.Eval -- --classifier encoder --score ../benchmark/failures.txt` | Skóre vět na stránce [Kde to selhává](kde-to-selhava.md). |

Značení 48 245 vět, měření a trénink trvaly dohromady 53 minut na pronajaté kartě NVIDIA A100, při ceně 2,21 dolaru za hodinu tedy asi 2 dolary. Bez instalace a zkoušek předtím.
