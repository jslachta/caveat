# Proč to nemá jednoduché řešení

Zadání zní jednoduše: ať telefon upozorní, když se mnou příspěvek manipuluje. Narazili jsme na to, že nejtěžší není naučit to stroj. Nejtěžší je říct mu, co má hledat.

## Lidé se neshodnou

> Vy se chováte jak totalitáři!

> Vy jste ten největší lupič.

Je to nálepkování? Autor projektu řekl u první věty ano, u druhé ne. Velký jazykový model Qwen řekl dvakrát ano a malý model v aplikaci, který se od něj učil, taky. Nikdo z nich se nespletl v počtech. Jen každý vidí hranici jinde.

[Zkuste si to na dvanácti větách sami.](https://jslachta.github.io/caveat/oznacte-si-to/)

## Přesná definice nestačí

Napsali jsme, co se počítá a co ne, i s příklady. Stojí tam výslovně, že prosté obvinění („lhář“) se nepočítá: nálepka musí být posměšná nebo pohrdavá. Výsledek:

- Větu „Takže je to prostě usvědčený lhář!“ Qwen přesto označil, česky i anglicky.
- Dostal 152 sporných vět, o kterých už rozhodl autor. Shodli se v 94. Házení mincí by dalo asi 76.
- Neshodne se ani sám se sebou. Na 48 245 vět jsme se ptali česky, a kde odpověď nebyla jasné ne, i anglicky. Definice i věta byly stejné. U nálepkování řekl 850krát dvakrát ano, ale 1 585krát jen česky.

Slova jako „posměšný“ nebo „pohrdavý“ si každý vyloží trochu po svém. Další věta v definici to jen posune o kus dál.

Kolik by se neshodli dva lidé mezi sebou, jsme nezměřili. Všechny lidské odpovědi jsou od jednoho člověka.

## Stroj převezme názor toho, kdo ho učil

Model se učí z příkladů, u kterých už někdo řekl ano, nebo ne. Naučí se tedy názor učitele, i s jeho omyly. Věta „Ti starouškové, seniorové, neskutečně strádají psychicky“ nikoho neuráží. Qwen ji přesto na českou otázku označil za nálepkování. Na anglickou odpověděl ne, a proto jsme ji jako příklad nepoužili. Kdyby se ptalo jen jednou, malý model by se učil, že je to urážka.

Když řekneme „model má pravdu v 80 % případů“, znamená to jen, že se v 80 % shodl s tím, kdo označil zkušební věty.

## Naučí se slova, ne úmysl

Na větu „Buď to zastavíme, nebo se město vylidní“ model upozorní. Na „Buď pojedeme vlakem, nebo autobusem“ taky, protože zní podobně. A posměšek „Kdyby hloupost nadnášela, starosta by se vznášel nad radnicí“ mine, protože v něm není žádné slovo, které zná jako urážku.

Nevidí ani okolí. „To je konec našeho města“ může být strašení, nebo popisek k fotce cedule na kraji obce. Další příklady jsou na stránce [Kde to selhává](kde-to-selhava.md).

## Víc dat, větší model?

- **Větší učitel:** zkusili jsme Qwen ve čtyřech velikostech. Největší se s autorem shodl v 87 větách ze 152, ani ne poloviční v 94. Větší model nemá správnější názor, jen jiný.
- **Větší model v telefonu:** na skutečných příspěvcích našel jazykový model Qwen 18 z 32 nálepkování, náš model 8. Pravdu měl v 18 z 24 upozornění, náš v 8 z 12; na tak málo větách se nedá říct, který je přesnější. Má ale čtyřicetkrát větší soubor a na otázku, *čí* názor je správný, neodpovídá o nic líp.
- **Víc dat:** nevíme. Kdo to chce zkusit, má připravený [návod](pridejte-data.md). Víc dat od stejného učitele ale znamená jen přesněji naučený názor téhož učitele.

## Hranici vždycky nastaví člověk

Model dá každé větě číslo. Od kterého čísla upozornit, rozhodl člověk. Přísnější hranice znamená méně planých poplachů a víc přehlédnutých vět, volnější naopak. Správná hranice neexistuje. My jsme zvolili raději méně upozornění, která obstojí.

## Co z toho plyne

Proto aplikace **ukazuje signály, ne verdikty**:

- označí konkrétní větu, řekne název techniky a jednu větu proč,
- nedává žádné skóre důvěryhodnosti,
- když nic nenajde, neřekne, že je vše v pořádku. Většinu nálepkování přehlédne.

Upozornění znamená jen: tady se zastavte a posuďte to sami. Totéž platí pro každý nástroj, který vám slíbí, že manipulaci pozná za vás. Ptejte se, kdo ho učil a kdo nastavil hranici.

Čísla z této stránky a jejich původ jsou v [benchmarku](benchmark.md).
