namespace Caveat.Core;

public sealed record LocalizedText(string En, string Cs);

public sealed record FindingType(string Id, LocalizedText Name, LocalizedText Explanation);

public sealed record ClassifierDescriptor(
    string Id,
    string Version,
    IReadOnlyList<string> PostLanguages,
    IReadOnlyList<FindingType> FindingTypes);
