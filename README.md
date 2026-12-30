# Mezi řádky (Caveat)

> **In English:** An Android app that points out sentences in a social media post that use a manipulative technique (name-calling, false dilemma, appeal to fear). Everything runs on the phone, nothing is sent anywhere. The repository shows the whole way: labelled sentences, training of a small model, its use in a .NET MAUI app, and honest measurements. The main result is that people and models do not agree on what the techniques are. The code is open source (Apache-2.0); the model weights are freely available for non-commercial use. The documentation is in Czech, code and comments are in English.

Aplikace pro Android, která u příspěvku ze sociální sítě upozorní na věty, u kterých je dobré zbystřit. Vložíte text nebo nasdílíte screenshot a ona označí nálepkování, falešné dilema a apel na strach. Na požádání ukáže i věty, které zůstaly těsně pod hranicí. Neověřuje fakta a neříká, čemu věřit. Všechno běží v telefonu, nic se nikam neposílá.

**[Stáhnout poslední APK](https://github.com/jslachta/caveat/releases/latest)**: na stránce vydání vyberte soubor s příponou `.apk`. Potřebujete Android 7 nebo novější a 64bitový telefon (ARM). Telefon se při instalaci může zeptat, jestli povolit aplikaci mimo Google Play. Jen pro nekomerční použití.

<p align="center"><img src="docs/obrazovka-vysledku.png" alt="Výsledek v aplikaci: vymyšlený příspěvek s očíslovanými pasážemi a pod ním názvy technik" width="300"></p>

Repozitář je hlavně **ukázka pro programátory, kteří strojové učení neznají**: jak se malý model naučí poznávat takové věty, jak se dostane do telefonu a jak zjistit, kde selhává.

**[Označte si to sami](https://jslachta.github.io/caveat/oznacte-si-to/)**: dvanáct vět ze Sněmovny. Zkuste, jestli se shodnete s autorem a se dvěma modely. Stačí pár minut a nemusíte umět programovat.

## Co z toho vyšlo

- **Povedlo se:** model má 60 MB, běží v telefonu bez připojení a na označených větách je lepší než jednoduché metody. Na skutečných příspěvcích měl u nálepkování pravdu v 8 z 12 upozornění.
- **Nepovedlo se:** našel jen 8 z 32 nálepkování. Naučil se spíš typické obraty než techniky samotné. Umělou naléhavost se nenaučil vůbec, příkladů bylo málo.
- **Hlavní výsledek:** na tom, co je nálepkování, se neshodne člověk s jazykovým modelem, který připravil data. A ten model se neshodne ani sám se sebou, když se ho zeptáte česky a pak anglicky. [Proč to nemá jednoduché řešení](docs/proc-to-nema-jednoduche-reseni.md).

Všechna čísla, i jak vznikla, jsou v [benchmarku](docs/benchmark.md).

## Cesta věty

```mermaid
flowchart LR
  subgraph PC["Jednou, na počítači"]
    A[Věty] --> B[Štítky od velkého<br>jazykového modelu] --> C[Trénink<br>malého modelu]
  end
  subgraph Phone["Pokaždé, v telefonu"]
    D[Text nebo<br>screenshot] --> E[Věty] --> F[Malý model:<br>skóre 0 až 1] --> G{Dosáhlo<br>prahu?} -- ano --> H[Upozornění]
  end
  C -. soubor 60 MB .-> F
```

## Kam dál

| Chci… | |
|---|---|
| pochopit, jak to funguje | [docs/jak-to-funguje.md](docs/jak-to-funguje.md) |
| vědět, proč je ta úloha těžká | [docs/proc-to-nema-jednoduche-reseni.md](docs/proc-to-nema-jednoduche-reseni.md) |
| vidět čísla a příklady chyb | [docs/benchmark.md](docs/benchmark.md), [docs/kde-to-selhava.md](docs/kde-to-selhava.md) |
| vyměnit klasifikátor nebo encoder | [docs/vymena-klasifikatoru.md](docs/vymena-klasifikatoru.md), [docs/vymena-encoderu.md](docs/vymena-encoderu.md) |
| natrénovat model | [training/README.md](training/README.md) |
| přidat data a zjistit, jestli pomohla | [docs/pridejte-data.md](docs/pridejte-data.md) |
| změřit ho na vlastních příspěvcích | [eval/README.md](eval/README.md) |
| vědět, co je v modelu a k čemu není | [MODEL_CARD.md](MODEL_CARD.md) |

## Sestavení

Testy a měření potřebují jen [.NET SDK 10](https://dotnet.microsoft.com/download). V kořeni repozitáře:

```
dotnet test --project Caveat.Core.Tests/Caveat.Core.Tests.csproj
dotnet run --project Caveat.Eval -- eval/examples --classifier encoder
```

Aplikace potřebuje navíc Android SDK (API 36), JDK 21 a `dotnet workload install maui-android`. Tenhle příkaz ji nainstaluje do připojeného telefonu (Android 7 a novější, 64 bitů):

```
dotnet build Caveat.App -f net10.0-android -t:Install
```

První sestavení stáhne knihovny a jazyková data pro čtení obrázků. Projekt pro iOS je jen připravený a nikdo ho nezkoušel.

## Chcete vlastní verzi?

Udělejte si fork, svolení nepotřebujete. Jen:

- ponechte soubory `LICENSE` a `NOTICE`,
- změňte název aplikace a `ApplicationId` (`eu.slachta.app.caveat`), aby se vaše verze nepletla s původní,
- začněte návodem [Přidejte data a změřte změnu](docs/pridejte-data.md), nejvíc chybí příklady umělé naléhavosti,
- počítejte s tím, že **model a aplikace sestavená s ním jsou jen pro nekomerční použití**. Komerční varianta neexistuje; kdo ji potřebuje, musí natrénovat vlastní model na jiných datech.

## Licence

Kód je open source pod [Apache-2.0](LICENSE). Váhy modelu jsou volně dostupné pro nekomerční použití ([CC BY-NC-SA 4.0](Caveat.App/Resources/Raw/encoder/LICENSE.md)). Trénovací data mají [vlastní podmínky](training/data/LICENSE.md). Cizí díla vyjmenovává [NOTICE](NOTICE).
