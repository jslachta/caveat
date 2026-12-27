namespace Caveat.Core;

public sealed record ExtractionThresholds
{
    /// <summary>A word below this confidence is "uncertain": it is visually marked and a finding touching it is not shown.</summary>
    public float UncertainWordConfidence { get; init; } = 0.80f;

    /// <summary>Mean confidence of the body below this value means a <see cref="ExtractionFailureReason.LowConfidence"/> failure.</summary>
    public float MinMeanBodyConfidence { get; init; } = 0.60f;

    /// <summary>Fewer words in the body means a <see cref="ExtractionFailureReason.NoText"/> failure.</summary>
    public int MinBodyWords { get; init; } = 3;

    public static ExtractionThresholds Default { get; } = new();
}
