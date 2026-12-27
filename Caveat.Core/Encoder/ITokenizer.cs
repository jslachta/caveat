namespace Caveat.Core;

/// <summary>
/// Cuts a text into pieces the encoder knows and returns their numbers (token ids). An encoder understands only the
/// numbering it was trained with, so the tokenizer is replaced together with it. See docs/jak-to-funguje.md.
/// </summary>
public interface ITokenizer
{
    /// <param name="maxTokens">Longer texts are cut off; the limit includes any markers the tokenizer adds.</param>
    long[] Encode(string text, int maxTokens);
}
