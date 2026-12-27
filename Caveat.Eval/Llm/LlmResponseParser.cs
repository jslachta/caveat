using System.Text.Json;
using Caveat.Core;

namespace Caveat.Eval;

/// <summary>Turns the JSON answer of the model into findings of one block.</summary>
public static class LlmResponseParser
{
    /// <summary>
    /// Expects <c>{"findings":[{"type":"false-dilemma","quote":"..."}]}</c>. Anything that cannot be used is
    /// dropped: malformed or truncated JSON yields no findings, and so does a quote that is not in the text.
    /// </summary>
    /// <param name="typePrefix">Classifier id put in front of the type, e.g. "llm" → "llm.false-dilemma".</param>
    public static IReadOnlyList<Finding> Parse(string json, string typePrefix, int blockIndex, string blockText)
    {
        var findings = new List<Finding>();
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("findings", out var items)
                || items.ValueKind != JsonValueKind.Array)
            {
                return findings;
            }

            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String
                    || !item.TryGetProperty("quote", out var quote) || quote.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                if (QuoteLocator.Find(blockText, quote.GetString()!) is { } position)
                {
                    findings.Add(new Finding(
                        $"{typePrefix}.{type.GetString()}",
                        blockIndex,
                        position.Start,
                        position.Length,
                        Confidence: 1f));
                }
            }
        }
        catch (JsonException)
        {
            // An answer cut off by the token limit or otherwise broken: better nothing than a guess.
            findings.Clear();
        }

        return findings;
    }
}
