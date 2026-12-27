using Caveat.Core;

namespace Caveat.App.Services;

/// <summary>
/// What the screens need from whichever classifier is registered, beyond <see cref="IClassifier"/>:
/// loading it ahead of time and a timing line for developer builds. Built in MauiProgram, so that
/// swapping the classifier stays a change of the registration only.
/// </summary>
public sealed record ClassifierRuntime(Func<CancellationToken, Task> WarmUpAsync, Func<string?> Diagnostics);
