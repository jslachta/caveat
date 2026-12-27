# Karta modelu

| | |
|---|---|
| Co to je | klasifikátor vět: pro každou větu čtyři skóre od 0 do 1 |
| Kde je | [`Caveat.App/Resources/Raw/encoder/`](Caveat.App/Resources/Raw/encoder/), verze 1.0 |
| Základ | [paraphrase-multilingual-MiniLM-L12-v2](https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2), doladěný; nad ním čtyři lineární hlavy |
| Formát | ONNX, int8, 60,1 MB; slovník zmenšený na 98 814 položek |
| Jazyky | čeština; angličtina jen okrajově (parlamentní projevy) |
| Licence | váhy jsou volně dostupné pro nekomerční použití, [CC BY-NC-SA 4.0](Caveat.App/Resources/Raw/encoder/LICENSE.md) |

## Co pozná

Nálepkování, falešné dilema a apel na strach. Definice s příklady jsou v [`training/types.yaml`](training/types.yaml).

Model počítá i skóre umělé naléhavosti, ale upozornění na ni je **vypnuté**: příkladů bylo jen 29. Zapnout ji může ten, kdo [přidá data](docs/pridejte-data.md#umělá-naléhavost-čeká-na-data).

## K čemu je

- Upozornit čtenáře na větu, u které má zbystřit. Rozhoduje čtenář.
- Ukázat, jak se takový model staví a měří.

## K čemu není

- **K hodnocení lidí, účtů ani médií.** Ani k jejich srovnávání nebo počítání, kdo manipuluje víc.
- **K mazání nebo řazení příspěvků** a k jakémukoli rozhodování bez člověka.
- **K potvrzení, že je text v pořádku.** Většinu nálepkování přehlédne.
- K ověřování faktů.
- K čemukoli komerčnímu.

## Na čem se učil

| Zdroj | Vět | Licence |
|---|---|---|
| ParlaMint 5.0, české parlamentní projevy | 4 692 | CC BY 4.0 |
| ParlaMint 5.0, britské parlamentní projevy | 2 144 | CC BY 4.0 |
| MU-NLPC/Propaganda, české novinové články (texty v repozitáři nejsou) | 5 164 | CC BY-NC-SA 4.0 |

**Štítky dělal jazykový model, ne lidé.** Je to [Qwen3-14B](https://huggingface.co/Qwen/Qwen3-14B) (Apache-2.0). Posoudil 48 245 vět, z nich se 12 000 vybralo k tréninku. Příklad techniky je jen věta, u které řekl ano na českou i na anglickou otázku. Odpovědi jsou v [`training/data/`](training/data/), skript v [`training/0_label.py`](training/0_label.py).

Člověk štítky nekontroloval. U 152 sporných vět s možným nálepkováním se s Qwenem shodl v 94.

Definice, otázky pro Qwen, kód a texty vznikaly s pomocí modelu Claude. Dřívější, nezveřejněná verze se učila i ze štítků od Claude. Tento model ani zveřejněná data z nich nevycházejí.

Příspěvky ze sociálních sítí v trénovacích datech nejsou.

## Jak je dobrý

České věty z parlamentu a novin, křížová validace, shoda se štítky modelu Qwen3-14B. Přepočteno na to, jak vzácné techniky v běžném textu jsou.

| Technika | Kladných vět | Průměrná přesnost | Najde při přesnosti 0,80 |
|---|---|---|---|
| falešné dilema | 204 | 0,45 | 19 % |
| nálepkování | 801 | 0,52 | 18 % |
| apel na strach | 417 | 0,36 | 9 % |

Na 50 skutečných příspěvcích, které označil jeden člověk: z 12 upozornění na nálepkování bylo 8 správných, z 32 nálepkování jich model našel 8. Na falešné dilema upozornil jednou, a to neprávem. Intervaly, srovnání s jinými metodami a původ čísel jsou v [benchmarku](docs/benchmark.md).

**Nezměřeno:** shoda dvou lidí mezi sebou, rychlost a paměť v telefonu, apel na strach a anglické texty na skutečných příspěvcích.

## Známé slabiny

- Reaguje na typické obraty, ne na úmysl. Stejnou techniku jinými slovy často mine.
- Každou větu vidí zvlášť, bez souvislosti. Ironii nepozná.
- Rozhodnutí může překlopit jediné znaménko, chybějící háček nebo chyba při čtení obrázku.
- Skóre není pravděpodobnost. I úplně mylné upozornění může mít skóre přes 0,93.
- Učil se na projevech a článcích, ne na krátkých příspěvcích se slangem a emoji.
- Text v cyrilici, řečtině a jiných písmech nepřečte.
- Převzal názory a omyly modelu, který připravil štítky.

Příklady: [Kde to selhává](docs/kde-to-selhava.md).

## Prahy

Falešné dilema 0,8854, nálepkování 0,9064, apel na strach 0,8975. Umělá naléhavost má 1,01, a protože skóre nikdy nepřesáhne 1, je tím vypnutá. Patří jen k těmto vahám. Po novém tréninku se musí spočítat znovu, viz [výměna encoderu](docs/vymena-encoderu.md).
