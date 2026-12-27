namespace Caveat.Core;

public interface IPostExtractor
{
    Task<ExtractionResult> ExtractAsync(Stream image, CancellationToken cancellationToken);
}
