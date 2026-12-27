namespace Caveat.Core;

public enum ExtractionFailureReason { NoText, LowConfidence, AmbiguousLayout, UnreadableImage }

public sealed record ExtractionFailure(ExtractionFailureReason Reason);

public abstract record ExtractionResult
{
    public sealed record Success(ExtractedPost Post) : ExtractionResult;

    public sealed record Failed(ExtractionFailure Failure) : ExtractionResult;
}
