using System.Text.RegularExpressions;

namespace Caveat.Core;

/// <summary>
/// Stand-in classifier with a handful of fixed patterns. It exists to exercise the contract, the pipeline and the
/// UI without a model; its hits are crude and it is not meant to be accurate.
/// </summary>
public sealed partial class RuleBasedClassifier : IClassifier
{
    public const string FalseDilemma = "rules.false-dilemma";
    public const string Labeling = "rules.labeling";
    public const string AppealToFear = "rules.appeal-to-fear";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    public ClassifierDescriptor Descriptor { get; } = new(
        Id: "rules",
        Version: "0.1",
        PostLanguages: ["cs", "en"],
        FindingTypes:
        [
            new FindingType(
                FalseDilemma,
                new LocalizedText("False dilemma", "Falešné dilema"),
                new LocalizedText(
                    "Presents only two options, although there may be more.",
                    "Nabízí jen dvě možnosti, i když jich může být víc.")),
            new FindingType(
                Labeling,
                new LocalizedText("Labeling", "Nálepkování"),
                new LocalizedText(
                    "Puts a label on people instead of giving an argument.",
                    "Označuje lidi nálepkou místo argumentu.")),
            new FindingType(
                AppealToFear,
                new LocalizedText("Appeal to fear", "Apel na strach"),
                new LocalizedText(
                    "Persuades by evoking fear rather than by evidence.",
                    "Přesvědčuje vyvoláním strachu místo důkazů.")),
        ]);

    public Task<IReadOnlyList<Finding>> ClassifyAsync(ExtractedPost post, CancellationToken cancellationToken)
    {
        var rules = post.Language == "cs" ? CzechRules() : EnglishRules();
        var findings = new List<Finding>();

        for (var i = 0; i < post.Blocks.Count; i++)
        {
            var block = post.Blocks[i];
            if (block.Kind != BlockKind.Body)
            {
                continue;
            }

            foreach (var (typeId, regex) in rules)
            {
                foreach (Match match in regex.Matches(block.Text))
                {
                    findings.Add(new Finding(typeId, i, match.Index, match.Length, Confidence: 1f));
                }
            }
        }

        return Task.FromResult<IReadOnlyList<Finding>>(findings);
    }

    private static (string TypeId, Regex Regex)[] EnglishRules() =>
    [
        (FalseDilemma, EnglishDilemmaRegex()),
        (Labeling, EnglishLabelRegex()),
        (AppealToFear, EnglishFearRegex()),
    ];

    private static (string TypeId, Regex Regex)[] CzechRules() =>
    [
        (FalseDilemma, CzechDilemmaRegex()),
        (Labeling, CzechLabelRegex()),
        (AppealToFear, CzechFearRegex()),
    ];

    [GeneratedRegex(@"\beither\b[^.!?\n]{1,80}?\bor\b[^.!?\n]*|\b(there is|we have) no other (way|option|choice)\b", Options)]
    private static partial Regex EnglishDilemmaRegex();

    [GeneratedRegex(@"\b(traitors?|sheeple|sheep|idiots?|morons?|fascists?|nazis?|commies|snowflakes?|puppets?|enem(y|ies) of the people)\b", Options)]
    private static partial Regex EnglishLabelRegex();

    [GeneratedRegex(@"\bbefore it(’|')?s too late\b|\b(is|are|will be) lost( forever)?\b|\bwill destroy\b[^.!?\n]*|\bthey are coming for\b[^.!?\n]*|\bcatastroph(e|ic)\b", Options)]
    private static partial Regex EnglishFearRegex();

    [GeneratedRegex(@"\bbuď\b[^.!?\n]{1,80}?\b(a)?nebo\b[^.!?\n]*|\b(není|nemáme) (jiná|jinou) (možnost|cesta|cestu)\b", Options)]
    private static partial Regex CzechDilemmaRegex();

    [GeneratedRegex(@"\b(zrádc\w*|vlastizrádc\w*|ovce|ovčan\w*|fašist\w*|komouš\w*|sluníčkář\w*|dezolát\w*|flastenc\w*|pravdoláskař\w*)\b", Options)]
    private static partial Regex CzechLabelRegex();

    [GeneratedRegex(@"\bnež bude pozdě\b|\b(je|bude|jsou|budou) (všechno |vše )?ztracen\w*\b|\bzničí\b[^.!?\n]*|\bpřijdou si pro\b[^.!?\n]*|\bkatastrof\w*\b", Options)]
    private static partial Regex CzechFearRegex();
}
