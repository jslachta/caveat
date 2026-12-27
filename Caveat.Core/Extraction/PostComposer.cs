using System.Text;

namespace Caveat.Core;

/// <summary>Builds the <see cref="ExtractedPost"/> that goes to classification, from pasted text or from blocks picked by the user.</summary>
public static class PostComposer
{
    /// <summary>Pasted text → a post with a single <see cref="BlockKind.Body"/> block and no OCR words.</summary>
    public static ExtractedPost FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var normalized = text.ReplaceLineEndings("\n").Trim();
        if (normalized.Length == 0)
        {
            throw new ArgumentException("Text is empty.", nameof(text));
        }

        return new ExtractedPost(
            LanguageDetector.Detect(normalized, fallback: "en"),
            [new PostBlock(BlockKind.Body, normalized, [])]);
    }

    /// <summary>
    /// Picked blocks → a post with a single <see cref="BlockKind.Body"/> block. Texts are joined in reading order
    /// with a newline; word positions are recalculated into the joined text.
    /// </summary>
    public static ExtractedPost FromSelection(ExtractedPost candidates, IReadOnlyList<int> selectedBlocks)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(selectedBlocks);

        var indexes = selectedBlocks.Distinct().Order().ToList();
        if (indexes.Count == 0)
        {
            throw new ArgumentException("No block is selected.", nameof(selectedBlocks));
        }

        if (indexes[0] < 0 || indexes[^1] >= candidates.Blocks.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(selectedBlocks));
        }

        var text = new StringBuilder();
        var words = new List<OcrWord>();
        foreach (var block in indexes.Select(i => candidates.Blocks[i]))
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            var offset = text.Length;
            words.AddRange(block.Words.Select(w => w with { Start = w.Start + offset }));
            text.Append(block.Text);
        }

        var joined = text.ToString();
        return new ExtractedPost(
            LanguageDetector.Detect(joined, fallback: candidates.Language),
            [new PostBlock(BlockKind.Body, joined, words)]);
    }
}
