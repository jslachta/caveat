namespace Caveat.Core;

/// <summary>A finding ready to be shown: the finding and its type from the classifier descriptor.</summary>
public sealed record EvaluatedFinding(Finding Finding, FindingType Type);

/// <summary>A near miss ready to be shown: which passage, which type and how far below its threshold.</summary>
public sealed record EvaluatedNearMiss(Finding Finding, FindingType Type, float Distance);

/// <summary>
/// The evaluation step of the pipeline: <see cref="ExtractedPost"/> → findings. Runs every registered classifier
/// that supports the language of the post, merges the results and drops findings that must not be shown.
/// </summary>
public sealed class PostEvaluator(IEnumerable<IClassifier> classifiers, ExtractionThresholds thresholds)
{
    private readonly IReadOnlyList<IClassifier> _classifiers = [.. classifiers];

    public IReadOnlyList<ClassifierDescriptor> Descriptors => [.. _classifiers.Select(c => c.Descriptor)];

    public async Task<IReadOnlyList<EvaluatedFinding>> EvaluateAsync(ExtractedPost post, CancellationToken cancellationToken)
    {
        var evaluated = new List<EvaluatedFinding>();
        var seen = new HashSet<(string TypeId, int Block, int Start, int Length)>();

        foreach (var classifier in _classifiers)
        {
            var descriptor = classifier.Descriptor;
            if (!descriptor.PostLanguages.Contains(post.Language))
            {
                continue;
            }

            var types = descriptor.FindingTypes.ToDictionary(t => t.Id);
            var findings = await classifier.ClassifyAsync(post, cancellationToken).ConfigureAwait(false);
            foreach (var finding in findings)
            {
                if (types.TryGetValue(finding.TypeId, out var type)
                    && IsInsideBlock(post, finding)
                    && !TouchesUncertainWord(post.Blocks[finding.BlockIndex], finding)
                    && seen.Add((finding.TypeId, finding.BlockIndex, finding.Start, finding.Length)))
                {
                    evaluated.Add(new EvaluatedFinding(finding, type));
                }
            }
        }

        return [.. evaluated
            .OrderBy(e => e.Finding.BlockIndex)
            .ThenBy(e => e.Finding.Start)
            .ThenBy(e => e.Finding.Length)];
    }

    /// <summary>
    /// Passages just below a threshold, the nearest first. Asked for only when the reader wants to see them, and never
    /// mixed with the findings. The same passages are dropped as in <see cref="EvaluateAsync"/>.
    /// </summary>
    public async Task<IReadOnlyList<EvaluatedNearMiss>> NearMissesAsync(ExtractedPost post, CancellationToken cancellationToken)
    {
        var result = new List<EvaluatedNearMiss>();
        foreach (var classifier in _classifiers.Where(c => c.Descriptor.PostLanguages.Contains(post.Language)))
        {
            var types = classifier.Descriptor.FindingTypes.ToDictionary(t => t.Id);
            foreach (var (finding, distance) in await classifier.NearMissesAsync(post, cancellationToken).ConfigureAwait(false))
            {
                if (types.TryGetValue(finding.TypeId, out var type)
                    && IsInsideBlock(post, finding)
                    && !TouchesUncertainWord(post.Blocks[finding.BlockIndex], finding))
                {
                    result.Add(new EvaluatedNearMiss(finding, type, distance));
                }
            }
        }

        return [.. result.OrderBy(m => m.Distance)];
    }

    private static bool IsInsideBlock(ExtractedPost post, Finding finding) =>
        finding.BlockIndex >= 0
        && finding.BlockIndex < post.Blocks.Count
        && finding.Start >= 0
        && finding.Length > 0
        && finding.Start + finding.Length <= post.Blocks[finding.BlockIndex].Text.Length;

    /// <summary>A passage built on a word the OCR was not sure about could be a misreading, so it is not shown.</summary>
    private bool TouchesUncertainWord(PostBlock block, Finding finding) =>
        block.Words.Any(w =>
            w.Confidence < thresholds.UncertainWordConfidence
            && w.Start < finding.Start + finding.Length
            && finding.Start < w.Start + w.Length);
}
