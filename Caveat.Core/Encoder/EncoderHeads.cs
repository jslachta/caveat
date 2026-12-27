using System.Text.Json;
using System.Text.Json.Serialization;

namespace Caveat.Core;

/// <summary>
/// heads.json: one linear head per finding type on top of the sentence vector of one specific encoder.
/// Written by the training pipeline (training/).
/// </summary>
public sealed record HeadsFile(
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("encoder")] HeadsEncoder Encoder,
    [property: JsonPropertyName("types")] IReadOnlyList<Head> Types)
{
    public static HeadsFile Parse(string json) =>
        JsonSerializer.Deserialize<HeadsFile>(json) ?? throw new InvalidDataException("heads.json is empty.");
}

/// <summary>Which encoder the heads belong to and how a sentence becomes a vector.</summary>
public sealed record HeadsEncoder(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("prefix")] string Prefix,
    [property: JsonPropertyName("pooling")] string Pooling,
    [property: JsonPropertyName("normalize")] bool Normalize,
    [property: JsonPropertyName("max_tokens")] int MaxTokens,
    [property: JsonPropertyName("dimension")] int Dimension);

/// <summary>
/// One finding type: how much each number of the sentence vector speaks for it (weights), and the score from which
/// it is reported (threshold). The weights are learned, the threshold was set by a person. See docs/jak-to-funguje.md.
/// </summary>
public sealed record Head(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("weights")] float[] Weights,
    [property: JsonPropertyName("bias")] float Bias,
    [property: JsonPropertyName("threshold")] float Threshold,
    [property: JsonPropertyName("training")] JsonElement Training)
{
    /// <summary>Score of a sentence between 0 and 1.</summary>
    public float Score(float[] vector)
    {
        var sum = Bias;
        for (var d = 0; d < vector.Length; d++)
        {
            sum += Weights[d] * vector[d];
        }

        // Sigmoid: squeezes any number into 0–1 and keeps the order.
        return 1f / (1f + MathF.Exp(-sum));
    }
}
