using Caveat.Core;

namespace Caveat.Eval;

/// <summary>Counts for one finding type. Precision and recall are null when there is nothing to divide by.</summary>
public sealed class TypeCounts
{
    public int TruePositives { get; set; }

    public int FalsePositives { get; set; }

    public int FalseNegatives { get; set; }

    public double? Precision =>
        TruePositives + FalsePositives == 0 ? null : (double)TruePositives / (TruePositives + FalsePositives);

    public double? Recall =>
        TruePositives + FalseNegatives == 0 ? null : (double)TruePositives / (TruePositives + FalseNegatives);
}

public static class ClassificationMetrics
{
    /// <summary>A predicted finding counts as a hit when at least this share of the shorter passage overlaps.</summary>
    private const double MinOverlap = 0.5;

    /// <summary>
    /// Classification is measured on the correct text of the sample, not on OCR output, so that reading errors
    /// do not leak into the classifier's numbers. Adds the sample's counts to <paramref name="counts"/>.
    /// </summary>
    /// <returns>What the classifier reported for this sample, as "type: passage" lines, for the verbose output.</returns>
    public static async Task<IReadOnlyList<string>> ScoreAsync(
        Sample sample,
        PostEvaluator evaluator,
        Dictionary<string, TypeCounts> counts)
    {
        var post = PostComposer.FromText(sample.Text) with { Language = sample.Language };
        var text = post.Blocks[0].Text;

        var predicted = (await evaluator.EvaluateAsync(post, CancellationToken.None))
            .Select(e => (Type: SentenceMetrics.CanonicalType(e.Finding.TypeId), e.Finding.Start, End: e.Finding.Start + e.Finding.Length))
            .ToList();
        var reported = predicted.Select(p => $"{p.Type}: {text[p.Start..p.End]}").ToList();

        foreach (var expected in sample.Findings)
        {
            var start = text.IndexOf(expected.Quote, StringComparison.Ordinal);
            if (start < 0)
            {
                continue; // Reported as a dataset error when loading.
            }

            var end = start + expected.Quote.Length;
            var type = SentenceMetrics.CanonicalType(expected.Type);
            var match = predicted.FindIndex(p => p.Type == type && Overlaps(p.Start, p.End, start, end));
            if (match >= 0)
            {
                predicted.RemoveAt(match);
                For(counts, type).TruePositives++;
            }
            else
            {
                For(counts, type).FalseNegatives++;
            }
        }

        foreach (var extra in predicted)
        {
            For(counts, extra.Type).FalsePositives++;
        }

        return reported;
    }

    /// <summary>"rules.false-dilemma" → "false-dilemma": the dataset is independent of the classifier.</summary>
    public static string GenericType(string typeId)
    {
        var dot = typeId.IndexOf('.');
        return dot < 0 ? typeId : typeId[(dot + 1)..];
    }

    private static bool Overlaps(int startA, int endA, int startB, int endB)
    {
        var overlap = Math.Min(endA, endB) - Math.Max(startA, startB);
        return overlap > 0 && overlap >= MinOverlap * Math.Min(endA - startA, endB - startB);
    }

    private static TypeCounts For(Dictionary<string, TypeCounts> counts, string type)
    {
        if (!counts.TryGetValue(type, out var value))
        {
            counts[type] = value = new TypeCounts();
        }

        return value;
    }
}
