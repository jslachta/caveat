using System.Text.Json;

namespace Caveat.Core.Tests;

/// <summary>
/// Token ids must match the original tokenizer exactly: a different id is a different word for the encoder.
/// The reference ids of 200 sentences come from the Hugging Face tokenizer of the bundled encoder.
/// </summary>
public class TokenizationParityTests
{
    private sealed record Sample(string Text, long[] Ids);

    [Fact]
    public void IdsMatchTheOriginalTokenizer()
    {
        var modelPath = Repository.File("Caveat.App", "Resources", "Raw", "encoder", "sentencepiece.bpe.model");
        Assert.SkipUnless(File.Exists(modelPath), "The bundled model is missing.");
        var tokenizer = new XlmRobertaTokenizer(modelPath);
        var samples = JsonSerializer.Deserialize<List<Sample>>(
            File.ReadAllText(Repository.File("training", "data", "parity", "token_ids.json")), JsonSerializerOptions.Web)!;
        Assert.Equal(200, samples.Count);

        Assert.All(samples, s => Assert.Equal(s.Ids, tokenizer.Encode(s.Text, maxTokens: 512)));
    }

    [Fact]
    public void LongTextIsCutAndKeepsTheEndMarker()
    {
        var modelPath = Repository.File("Caveat.App", "Resources", "Raw", "encoder", "sentencepiece.bpe.model");
        Assert.SkipUnless(File.Exists(modelPath), "The bundled model is missing.");
        var tokenizer = new XlmRobertaTokenizer(modelPath);
        var text = string.Join(' ', Enumerable.Repeat("slovo", 50));

        var full = tokenizer.Encode(text, maxTokens: 512);
        var cut = tokenizer.Encode(text, maxTokens: 10);

        Assert.Equal([.. full.Take(9), full[^1]], cut);
    }
}
