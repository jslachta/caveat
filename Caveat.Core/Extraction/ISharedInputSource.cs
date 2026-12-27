namespace Caveat.Core;

/// <summary>What the user handed to the app: an image to read, or the text of a post.</summary>
public abstract record SharedInput
{
    public sealed record Image(Stream Content) : SharedInput;

    public sealed record Text(string Content) : SharedInput;
}

public interface ISharedInputSource
{
    /// <summary>Raised when a new shared or picked input arrives.</summary>
    event EventHandler? InputAvailable;

    /// <summary>Returns the pending input and removes it; null when there is none.</summary>
    Task<SharedInput?> TakeAsync(CancellationToken cancellationToken);
}
