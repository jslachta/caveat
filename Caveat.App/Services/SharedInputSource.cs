using System.Collections.Concurrent;
using Caveat.Core;

namespace Caveat.App.Services;

/// <summary>
/// Single entry point for everything the user hands to the app: the text field and the photo picker on the home
/// screen, and the platform share target. Inputs wait in a queue, so a share that starts the app is not lost
/// before the UI is ready.
/// </summary>
public sealed class SharedInputSource : ISharedInputSource
{
    private readonly ConcurrentQueue<SharedInput> _pending = new();

    public event EventHandler? InputAvailable;

    public void Offer(SharedInput input)
    {
        _pending.Enqueue(input);
        InputAvailable?.Invoke(this, EventArgs.Empty);
    }

    public Task<SharedInput?> TakeAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_pending.TryDequeue(out var input) ? input : null);
}
