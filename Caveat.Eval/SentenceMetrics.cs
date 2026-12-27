using Caveat.Core;

namespace Caveat.Eval;

/// <summary>
/// Counts for one type in one stratum of format 2 samples. A sentence counts as fired when a finding of the type
/// overlaps it. "unsure" labels are counted both ways: strict treats them as "no", lenient as "yes".
/// </summary>
public sealed class SentenceCounts
{
    public int Sentences { get; set; }

    public int Yes { get; set; }

    public int Unsure { get; set; }

    public int Fired { get; set; }

    public int FiredYes { get; set; }

    public int FiredUnsure { get; set; }

    public (int Tp, int Fp, int Fn) Strict => (FiredYes, Fired - FiredYes, Yes - FiredYes);

    public (int Tp, int Fp, int Fn) Lenient =>
        (FiredYes + FiredUnsure, Fired - FiredYes - FiredUnsure, Yes + Unsure - FiredYes - FiredUnsure);

    public void Add(SentenceCounts other)
    {
        Sentences += other.Sentences;
        Yes += other.Yes;
        Unsure += other.Unsure;
        Fired += other.Fired;
        FiredYes += other.FiredYes;
        FiredUnsure += other.FiredUnsure;
    }
}

public static class SentenceMetrics
{
    /// <summary>Ids of the model-free rules and of the old dataset format, mapped to training/types.yaml.</summary>
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.Ordinal)
    {
        ["false-dilemma"] = "false_dilemma",
        ["labeling"] = "name_calling",
        ["appeal-to-fear"] = "fear_appeal",
    };

    /// <summary>"rules.labeling" → "name_calling", "encoder.name_calling" → "name_calling".</summary>
    public static string CanonicalType(string typeId)
    {
        var generic = ClassificationMetrics.GenericType(typeId);
        return Aliases.GetValueOrDefault(generic, generic);
    }

    /// <summary>
    /// Runs the classifier on the sample's text and adds its counts to <paramref name="counts"/>
    /// (key: stratum, then type). Only for annotated, readable format 2 samples.
    /// </summary>
    /// <returns>Fired types per sentence, for the verbose output.</returns>
    public static async Task<IReadOnlyList<IReadOnlySet<string>>> ScoreAsync(
        Sample sample,
        PostEvaluator evaluator,
        Dictionary<string, Dictionary<string, SentenceCounts>> counts)
    {
        var post = PostComposer.FromText(sample.Text) with { Language = sample.Language };
        var findings = (await evaluator.EvaluateAsync(post, CancellationToken.None))
            .Select(e => (Type: CanonicalType(e.Finding.TypeId), e.Finding.Start, End: e.Finding.Start + e.Finding.Length))
            .ToList();

        var fired = new List<IReadOnlySet<string>>();
        var stratum = counts.TryGetValue(sample.Stratum!, out var existing) ? existing : counts[sample.Stratum!] = [];
        for (var i = 0; i < sample.Sentences.Count; i++)
        {
            var start = sample.SentenceStarts[i];
            var end = start + sample.Sentences[i].Text.Length;
            var types = findings.Where(f => f.Start < end && f.End > start).Select(f => f.Type).ToHashSet(StringComparer.Ordinal);
            fired.Add(types);

            foreach (var type in Dataset.Types.Concat(types).Distinct())
            {
                if (!stratum.TryGetValue(type, out var c))
                {
                    stratum[type] = c = new SentenceCounts();
                }

                var label = sample.Sentences[i].Labels.GetValueOrDefault(type, "no");
                var hit = types.Contains(type);
                c.Sentences++;
                c.Yes += label == "yes" ? 1 : 0;
                c.Unsure += label == "unsure" ? 1 : 0;
                c.Fired += hit ? 1 : 0;
                c.FiredYes += hit && label == "yes" ? 1 : 0;
                c.FiredUnsure += hit && label == "unsure" ? 1 : 0;
            }
        }

        return fired;
    }

    /// <summary>Wilson score interval, 95 %, of <paramref name="successes"/> out of <paramref name="trials"/>.</summary>
    public static (double Low, double High)? Wilson(int successes, int trials)
    {
        if (trials == 0)
        {
            return null;
        }

        const double z = 1.959964;
        var p = (double)successes / trials;
        var denominator = 1 + z * z / trials;
        var centre = (p + z * z / (2 * trials)) / denominator;
        var half = z * Math.Sqrt(p * (1 - p) / trials + z * z / (4.0 * trials * trials)) / denominator;
        return (Math.Max(0, centre - half), Math.Min(1, centre + half));
    }
}
