using Microsoft.ML.Tokenizers;

namespace Caveat.Core;

/// <summary>
/// Tokenizer of the XLM-RoBERTa family (MiniLM, multilingual-e5). These models number the pieces of their
/// SentencePiece file from one, not from zero, and expect a begin and an end marker around the text.
/// TokenizationParityTests compares it with the original tokenizer.
/// </summary>
public sealed class XlmRobertaTokenizer : ITokenizer
{
    private const int Begin = 0;
    private const int End = 2;
    private const int Unknown = 3;

    private readonly SentencePieceTokenizer _pieces;

    public XlmRobertaTokenizer(string sentencePieceModelPath)
    {
        using var model = File.OpenRead(sentencePieceModelPath);
        // The library would add the markers with SentencePiece numbers, so Encode adds them itself.
        _pieces = SentencePieceTokenizer.Create(model, addBeginningOfSentence: false, addEndOfSentence: false);
    }

    public long[] Encode(string text, int maxTokens)
    {
        var pieces = _pieces.EncodeToIds(text).Take(maxTokens - 2).Select(id => id == 0 ? Unknown : id + 1L);
        return [Begin, .. pieces, End];
    }
}
