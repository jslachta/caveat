namespace Caveat.Core;

/// <summary>OCR output independent of the OCR library. <see cref="Confidence"/> is 0–1, <see cref="Language"/> may be missing.</summary>
public sealed record OcrToken(string Text, float Confidence, BoundingBox Bounds, string? Language);

/// <summary>A line as the engine saw it. <see cref="EngineBlock"/> is the engine's block number (only a hint for segmentation).</summary>
public sealed record OcrLine(IReadOnlyList<OcrToken> Words, int EngineBlock);

public sealed record OcrPage(int Width, int Height, IReadOnlyList<OcrLine> Lines);

public interface IOcrEngine
{
    /// <summary>Returns null when the image cannot be decoded.</summary>
    Task<OcrPage?> RecognizeAsync(Stream image, CancellationToken cancellationToken);
}
