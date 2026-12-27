# Jak vyměnit encoder

Encoder je síť, která z věty udělá řadu čísel (vektor). Nad ním jsou **hlavy**: pro každou techniku jedna, z vektoru spočítá skóre. Věta se ukáže jako nález, když skóre dosáhne **prahu**.

Encoder, tokenizer, hlavy a prahy patří k sobě. Vyměnit jen jeden soubor nejde: hlavy se naučily číst vektory jednoho konkrétního encoderu a jiný encoder je má poskládané jinak. Proto výměna znamená nový trénink.

Postup ukazuje `intfloat/multilingual-e5-small`. Je stejně velký a má stejný druh tokenizeru, takže se obejde bez nového kódu. **Jak dobrý by s ním klasifikátor byl, jsme neměřili.**

## 1. Popište encoder

Na konec [`training/encoders.yaml`](../training/encoders.yaml) přidejte:

```yaml
e5-small:
  repo: intfloat/multilingual-e5-small
  revision: 614241f622f53c4eeff9890bdc4f31cfecc418b3
  license: MIT
  prefix: "query: "
  pooling: mean
  normalize: true
  tokenizer: xlm-roberta
```

Tři hodnoty se liší model od modelu a najdete je v jeho repozitáři:

- `prefix`: text, který se dává před každou větu. Je v popisu modelu. Tenhle s ním byl trénovaný.
- `pooling`: jak se z vektorů jednotlivých slov udělá jeden pro větu. Je v `1_Pooling/config.json`. Umíme jen průměr (`mean`).
- `normalize`: jestli se vektor zkrátí na délku jedna. Je v `modules.json`.

Špatná hodnota nezpůsobí chybu, jen horší výsledky.

## 2. Projděte cestu nanečisto

V adresáři `training/` (instalaci popisuje [`training/README.md`](../training/README.md)):

```
uv run python 1_prepare.py --smoke --encoder=e5-small
uv run python 2_evaluate.py --smoke --encoder=e5-small
uv run python 3_train.py --smoke --encoder=e5-small
uv run python 4_export.py --smoke --encoder=e5-small
dotnet run --project ../Caveat.Eval -- ../eval/examples --classifier encoder --encoder work/smoke/model
```

Poslední příkaz načte model v .NET. Když doběhne, encoder jde vyexportovat a .NET ho umí spustit. O kvalitě to neříká nic, model z `--smoke` je k ničemu.

## 3. Co se stane, když hlavy zůstanou staré

MiniLM i e5 dávají vektor o 384 číslech. Hlavy jednoho tak jdou na vektor druhého použít bez jediné chyby a vyjde skóre, které nic neznamená. Zkuste to: v `training/work/smoke/model/` nahraďte `heads.json` souborem z aplikace a pusťte poslední příkaz znovu.

```
cp ../Caveat.App/Resources/Raw/encoder/heads.json work/smoke/model/heads.json
dotnet run --project ../Caveat.Eval -- ../eval/examples --classifier encoder --encoder work/smoke/model
```

Nástroj doběhne, jako by se nic nestalo, a vypíše nálezy, které nic neznamenají. **Aplikace se zachová stejně, záměnu nepozná.** Hlídat to musíte vy.

V `heads.json` je otisk (`sha256`) encoderu, ke kterému hlavy patří. Skutečný otisk souboru zjistíte takto a musí být stejný:

```
uv run python -c "import hashlib; print(hashlib.sha256(open('work/smoke/model/encoder.int8.onnx', 'rb').read()).hexdigest())"
```

Když se liší, nepřepisujte otisk, ale vezměte správný `heads.json`. Skript `4_export.py` zapisuje oba soubory najednou, takže po celém tréninku k sobě patří.

Tokenizer otisk nemá. Hlídají ho testy v kroku 4.

## 4. Natrénujte naostro

```
uv run python 1_prepare.py --encoder=e5-small
uv run python 2_evaluate.py --encoder=e5-small
uv run python 3_train.py --encoder=e5-small
uv run python 4_export.py --encoder=e5-small --install
dotnet test --project ../Caveat.Core.Tests/Caveat.Core.Tests.csproj
```

Na procesoru počítejte s mnoha hodinami (MiniLM asi jedenáct), na grafické kartě s desítkami minut. Před prvním krokem doplňte věty z MUNI, viz `training/README.md`.

`--install` přepíše model v aplikaci a referenční hodnoty pro testy. Testy pak ověří, že C# dělí text na stejné kousky a počítá stejná skóre jako Python. Když neprojdou, model nepoužívejte: prahy by v aplikaci neplatily.

Prahy se spočítají znovu samy. **Staré prahy k novým hlavám nepatří**, i když čísla vypadají podobně.

## 5. Porovnejte se starým

- Po `2_evaluate.py` a před `--install` spusťte `uv run python 5_compare.py --encoder=e5-small`. Porovná nový model s tím v aplikaci na stejných větách.
- Vlastní příspěvky, které v tréninku nebyly: postup je ve [výměně klasifikátoru](vymena-klasifikatoru.md#bez-měření-je-výměna-jen-naděje).

Nakonec upravte `LICENSE.md` u modelu a `NOTICE`, protože nový encoder má jinou licenci a autora.

## Encoder s jiným tokenizerem

Třeba `Seznam/small-e-czech` je jen český a menší, ale text dělí jiným způsobem (WordPiece). To už bez programování nejde:

- v C# nová třída s rozhraním [`ITokenizer`](../Caveat.Core/Encoder/ITokenizer.cs) a její použití v `MauiProgram.cs` a `Caveat.Eval/Program.cs`,
- v Pythonu jiné soubory v `1_prepare.py` (`ENCODER_FILES`) a jiná značka výplně (`<pad>`) v `model.py`,
- ve `4_export.py` vynechat prořezání slovníku, `vocabulary.py` umí jen tokenizer rodiny XLM-RoBERTa.

Jako první napište test proti `token_ids.json`. Chybný tokenizer se jinak pozná jen podle špatných výsledků.
