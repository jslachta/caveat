using Caveat.Core;

namespace Caveat.Eval;

/// <summary>Extraction result of one sample with an image.</summary>
/// <param name="ExpectedOutcome">"read", or the expected failure reason.</param>
/// <param name="ActualOutcome">"read", or the actual failure reason.</param>
/// <param name="SuggestionCer">Character error rate of the text the user gets without touching the preselection.</param>
/// <param name="BestCer">Character error rate of the best possible selection of blocks: what OCR and cutting allow.</param>
/// <param name="Taps">Blocks the user has to add or remove to get from the preselection to the best selection.</param>
public sealed record ExtractionScore(
    string Sample,
    string ExpectedOutcome,
    string ActualOutcome,
    double? SuggestionCer,
    double? BestCer,
    int? Taps)
{
    public bool OutcomeIsCorrect => ExpectedOutcome == ActualOutcome;
}

public static class ExtractionMetrics
{
    private const string Read = "read";

    private sealed class FixedOcr(OcrPage page) : IOcrEngine
    {
        public Task<OcrPage?> RecognizeAsync(Stream image, CancellationToken cancellationToken) =>
            Task.FromResult<OcrPage?>(page);
    }

    public static async Task<ExtractionScore> ScoreAsync(Sample sample, OcrPage page, ExtractionThresholds thresholds)
    {
        var extractor = new HeuristicPostExtractor(new FixedOcr(page), thresholds);
        var result = await extractor.ExtractAsync(Stream.Null, CancellationToken.None);
        var expectedOutcome = sample.Unreadable ?? Read;

        if (result is not ExtractionResult.Success success)
        {
            var reason = ((ExtractionResult.Failed)result).Failure.Reason.ToString();
            return new ExtractionScore(sample.Name, expectedOutcome, reason, null, null, null);
        }

        if (sample.Unreadable is not null)
        {
            return new ExtractionScore(sample.Name, expectedOutcome, Read, null, null, null);
        }

        var candidates = success.Post;
        var suggested = Enumerable.Range(0, candidates.Blocks.Count)
            .Where(i => candidates.Blocks[i].Kind == BlockKind.Body)
            .ToHashSet();
        var best = BestSelection(candidates, sample.Text);

        return new ExtractionScore(
            sample.Name,
            expectedOutcome,
            Read,
            Cer(candidates, suggested, sample.Text),
            Cer(candidates, best, sample.Text),
            suggested.Except(best).Count() + best.Except(suggested).Count());
    }

    private static double Cer(ExtractedPost candidates, HashSet<int> selection, string expected) =>
        selection.Count == 0
            ? 1
            : TextDistance.CharacterErrorRate(expected, PostComposer.FromSelection(candidates, [.. selection]).Blocks[0].Text);

    /// <summary>
    /// The selection a careful user would make: start with every block and keep removing the block whose removal
    /// brings the joined text closest to the expected text, until no removal helps.
    /// </summary>
    private static HashSet<int> BestSelection(ExtractedPost candidates, string expected)
    {
        var selection = Enumerable.Range(0, candidates.Blocks.Count).ToHashSet();
        var current = Cer(candidates, selection, expected);

        while (selection.Count > 1)
        {
            var (bestIndex, bestCer) = (-1, current);
            foreach (var index in selection)
            {
                var without = new HashSet<int>(selection);
                without.Remove(index);
                var cer = Cer(candidates, without, expected);
                if (cer < bestCer)
                {
                    (bestIndex, bestCer) = (index, cer);
                }
            }

            if (bestIndex < 0)
            {
                break;
            }

            selection.Remove(bestIndex);
            current = bestCer;
        }

        return selection;
    }
}
