namespace Caveat.Core;

/// <summary>Thrown when a classifier needs model files that are not there.</summary>
public sealed class ModelNotReadyException() : InvalidOperationException("The model files are missing.");
