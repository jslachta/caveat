# Jak vyměnit klasifikátor

Klasifikátor je část, která v textu příspěvku hledá podezřelá místa. Aplikaci je jedno, jak to dělá. Potřebuje jen třídu s rozhraním [`IClassifier`](../Caveat.Core/Evaluation/IClassifier.cs), ve kterém stačí napsat dva členy:

- `Descriptor`: co umí najít, v jakých jazycích, a texty, které uvidí uživatel,
- `ClassifyAsync`: text dovnitř, seznam nálezů ven. Nález je typ, začátek a délka v textu a jistota.

Třetí, `NearMissesAsync`, je nepovinný: vrací věty těsně pod prahem, které aplikace ukáže na požádání. Bez něj se zobrazí, že žádná taková věta nebyla.

V repozitáři jsou tři:

| Klasifikátor | Jak hledá | Kde běží |
|---|---|---|
| [`RuleBasedClassifier`](../Caveat.Core/Evaluation/RuleBasedClassifier.cs) | pevné vzory slov | kdekoli, bez modelu |
| [`EncoderHeadsClassifier`](../Caveat.Core/Encoder/EncoderHeadsClassifier.cs) | malý natrénovaný model | v aplikaci |
| [`LlmClassifier`](../Caveat.Eval/Llm/LlmClassifier.cs) | velký jazykový model ze souboru GGUF | jen na počítači v `Caveat.Eval` |

Následující postup přidá čtvrtý. Upozorní na text psaný VELKÝMI PÍSMENY.

## 1. Napište třídu

Nový soubor `Caveat.Core/Evaluation/ShoutingClassifier.cs`:

```csharp
using System.Text.RegularExpressions;

namespace Caveat.Core;

/// <summary>Points out passages written in capital letters.</summary>
public sealed class ShoutingClassifier : IClassifier
{
    private const string Capitals = "shouting.capitals";

    public ClassifierDescriptor Descriptor { get; } = new(
        Id: "shouting",
        Version: "1.0",
        PostLanguages: ["cs", "en"],
        FindingTypes:
        [
            new FindingType(
                Capitals,
                new LocalizedText("Shouting", "Křik"),
                new LocalizedText("Capital letters add force, not arguments.", "Velká písmena přidávají důraz, ne argumenty.")),
        ]);

    public Task<IReadOnlyList<Finding>> ClassifyAsync(ExtractedPost post, CancellationToken cancellationToken)
    {
        var findings = new List<Finding>();
        for (var block = 0; block < post.Blocks.Count; block++)
        {
            foreach (Match match in Regex.Matches(post.Blocks[block].Text, @"\b\p{Lu}{3,}(\s+\p{Lu}{2,})+\b"))
            {
                findings.Add(new Finding(Capitals, block, match.Index, match.Length, Confidence: 1f));
            }
        }

        return Task.FromResult<IReadOnlyList<Finding>>(findings);
    }
}
```

Id typu začíná id klasifikátoru a tečkou, aby se typy z různých klasifikátorů nepletly.

## 2. Zapojte ji do aplikace

V [`MauiProgram.cs`](../Caveat.App/MauiProgram.cs) najděte řádek

```csharp
services.AddSingleton<IClassifier>(sp => sp.GetRequiredService<EncoderHeadsClassifier>());
```

- **Přidat vedle modelu:** pod něj napište `services.AddSingleton<IClassifier, ShoutingClassifier>();`. Poběží oba a nálezy se spojí.
- **Nahradit model:** řádek tím přepište. Aby se model zbytečně nenačítal do paměti, přepište i registraci `ClassifierRuntime` pod ním na `services.AddSingleton(new ClassifierRuntime(_ => Task.CompletedTask, () => null));`

Obrazovky se nemění. Název a vysvětlení nálezu si vezmou z `Descriptor`.

## 3. Změřte ji

Do [`Caveat.Eval/Program.cs`](../Caveat.Eval/Program.cs) přidejte do `switch (classifierName)` větev:

```csharp
    case "shouting":
        classifiers = [new ShoutingClassifier()];
        break;
```

Připravte adresář `eval/dataset/` s příklady. Git ho ignoruje. Jeden příklad je jeden soubor, třeba `eval/dataset/0001.json`:

```json
{
  "language": "cs",
  "text": "Ráno pršelo. TOHLE UŽ STAČILO, řekl soused. V NATO jsme od roku 1999.",
  "unreadable": null,
  "findings": [ { "type": "capitals", "quote": "TOHLE UŽ STAČILO" } ]
}
```

A spusťte:

```
dotnet run --project Caveat.Eval -- --classifier shouting --verbose
```

Výstup řekne, kolik nálezů bylo správně (TP), kolik planých (FP) a kolik jich chybí (FN). Celý formát je v [`eval/README.md`](../eval/README.md).

## Bez měření je výměna jen naděje

Jeden příklad nic nedokazuje, ukazuje jen, že se to spustilo. Že nový klasifikátor vypadá na pár ukázkách lépe, neznamená, že lepší je. Než ho pustíte k lidem:

1. Sežeňte příspěvky, které jste při psaní neviděli, a označte je **dřív**, než uvidíte výstup.
2. Pusťte na nich starý i nový klasifikátor a porovnejte.
3. Podívejte se na interval u přesnosti, ne jen na procento. Osm správných z deseti vypadá jako 80 %, ale skutečná hodnota může být kdekoli mezi 49 a 94 %.
4. Dejte tytéž příspěvky označit ještě někomu. Nejspíš se neshodnete, a pak ani jedno číslo není „pravda“.
