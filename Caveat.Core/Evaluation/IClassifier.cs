namespace Caveat.Core;

public interface IClassifier
{
    ClassifierDescriptor Descriptor { get; }

    Task<IReadOnlyList<Finding>> ClassifyAsync(ExtractedPost post, CancellationToken cancellationToken);

    /// <summary>Passages just below the threshold. Empty for a classifier that only says yes or no.</summary>
    Task<IReadOnlyList<NearMiss>> NearMissesAsync(ExtractedPost post, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<NearMiss>>([]);
}
