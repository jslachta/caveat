# Kde to selhává

Příklady jsou seřazené podle příčiny. Skóre jsou z modelu v aplikaci. Aplikace upozorní, když skóre dosáhne prahu: falešné dilema 0,885, nálepkování 0,906, apel na strach 0,897. Prahy jsme nastavili my, a to pro každou techniku jinak.

Věty označené (S) zazněly v Poslanecké sněmovně (korpus ParlaMint-CZ, CC BY 4.0). Ostatní jsou vymyšlené.

Příklady jsme vybírali tak, aby bylo příčinu vidět. **Jak často která nastává, z nich nepoznáte.** Kolik chyb dělá model celkově, je v [benchmarku](benchmark.md).

## 1. Štítek, na kterém se lidé neshodnou

| Věta | Autor projektu | Skóre | Upozorní |
|---|---|---|---|
| Vy jste ten největší lupič. (S) | ne | 0,940 | ano |
| Vy se chováte jak totalitáři! (S) | ano | 0,930 | ano |
| Tihle lidé jsou čistí teoretici, ti vůbec nechápou, jak funguje ekonomika. (S) | ano | 0,868 | ne |

Model se s autorem shodne jen u jedné. Jestli jsou zbylé dvě chyby, záleží na tom, koho se zeptáte. Víc trénování na to odpověď nedá.

## 2. Naučený obrat místo techniky

Model se z příkladů naučil hlavně, jak techniky obvykle znějí.

| Věta | Skóre | Upozorní |
|---|---|---|
| Buď zastavíme tohle zdražování, nebo se rozlučme s normálním životem ve městě. | 0,931 | ano |
| Buď si toho konečně všimneme a vyženeme je, nebo tu za pár let nebude bydlet nikdo normální. | 0,755 | ne |
| Buď pojedeme vlakem, nebo autobusem. | 0,925 | ano |
| Jediná cesta na vrchol vede přes sedlo. | 0,898 | ano |

První dvě věty dělají totéž, model pozná jen první. Další dvě o ničem nemanipulují, jen obsahují „buď, nebo“ a „jediná cesta“.

| Věta | Skóre | Upozorní |
|---|---|---|
| Přijdeme o všechno a naše děti budou žít v bídě. | 0,939 | ano |
| Jestli tohle projde, do roka tu nezbude jediný fungující obchod. | 0,758 | ne |

| Věta | Skóre | Upozorní |
|---|---|---|
| Ti pokrytci z radnice nám budou kázat o šetření. | 0,941 | ano |
| Na radnici sedí samí tupci. | 0,146 | ne |

## 3. Upozornění bez důvodu

| Věta | Skóre | Upozorní |
|---|---|---|
| Vy jste neni svrchovaná vláda! (S) | 0,937 | ano |
| Vy prostě lidi, kteří řeknou pravdu nebo svobodně vyjadřují svůj názor, označíte za dezinformátory. (S) | 0,913 | ano |

V první větě žádná nálepka není. Druhá jen popisuje, jak někoho nazývá někdo jiný, a to se podle definice nepočítá. Autor projektu ani Qwen, od kterého se model učil, je za nálepkování nepovažují.

**Skóre není pravděpodobnost, že má model pravdu.** Říká jen, jak moc se věta podobá příkladům, které dostal. Proto ho aplikace neukazuje.

## 4. Chybí souvislost

Model vidí každou větu zvlášť. Neví, o čem je příspěvek ani jak je myšlený.

| Věta | Skóre | Upozorní |
|---|---|---|
| Kdyby hloupost nadnášela, starosta by se vznášel nad radnicí. | 0,175 | ne |

Posměšek, který člověk pochopí hned. Žádné urážlivé slovo na starostu ale neukazuje přímo.

| Věta | Skóre | Upozorní |
|---|---|---|
| To je konec našeho města. | 0,248 | ne |

Může to být strašení, ale i popisek fotky cedule na kraji města. Model neupozorní ani na jedno.

## 5. Rozhodne maličkost

| Věta | Skóre | Upozorní |
|---|---|---|
| Starosta je obyčejný kašpar. | 0,889 | ne |
| Starosta je obyčejný kašpar! | 0,920 | ano |
| „Starosta je obyčejný kašpar.“ | 0,896 | ne |

Slova jsou stejná, mění se jen znaménka. Vykřičník větu posune přes práh. Při tréninku jsme interpunkci schválně obměňovali, úplně to nepomohlo.

## 6. Chyba při čtení obrázku

| Věta | Skóre | Upozorní |
|---|---|---|
| Ti pokrytci z radnice nám budou kázat o šetření. | 0,941 | ano |
| Ti p0krytci z radnice nam budou kázat o šetřenl. | 0,932 | ano |

Tady model několik překlepů ustál. Spolehnout se na to nedá, hlavně u vět blízko prahu. Aplikace navíc slova, která přečetla nejistě, podtrhne a nález v nich nezobrazí. Kolik nálezů se kvůli čtení ztratí, jsme neměřili.

## Zkuste vlastní věty

Napište je do souboru, každou na jeden řádek, a v kořeni repozitáře spusťte:

```
dotnet run --project Caveat.Eval -- --classifier encoder --score vety.txt
```

Hvězdička znamená, že by aplikace upozornila.
