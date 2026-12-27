namespace Caveat.Core;

/// <summary>
/// No free text: the name and the explanation are looked up in the classifier descriptor by <see cref="TypeId"/>.
/// <see cref="TypeId"/> is unique across classifiers by the convention <c>classifierId.type</c>.
/// </summary>
public sealed record Finding(string TypeId, int BlockIndex, int Start, int Length, float Confidence);

/// <summary>
/// A passage that stayed just below the threshold of a type. It is not a finding: it is shown only when the reader asks.
/// </summary>
/// <param name="Distance">How much the score was below the threshold; 0 is the threshold itself.</param>
public sealed record NearMiss(Finding Finding, float Distance);
