using System.Text;

namespace Caveat.Eval;

/// <summary>
/// Finds the position of a passage the model quoted. The model returns the quote, never a position, so a passage
/// that is not in the text cannot be shown: a quote that is not found means the finding is dropped.
/// </summary>
public static class QuoteLocator
{
    /// <summary>Shorter quotes are too likely to match by accident.</summary>
    private const int MinQuoteLength = 3;

    /// <summary>
    /// Returns the position of <paramref name="quote"/> in <paramref name="text"/>, or null. Differences in
    /// whitespace (a line break instead of a space) and in typographic quotes, apostrophes and dashes are
    /// tolerated; everything else has to match exactly, including case and diacritics.
    /// </summary>
    public static (int Start, int Length)? Find(string text, string quote)
    {
        var (normalizedText, map) = Normalize(text);
        var (normalizedQuote, _) = Normalize(quote);
        normalizedQuote = normalizedQuote.Trim();
        if (normalizedQuote.Length < MinQuoteLength)
        {
            return null;
        }

        var index = normalizedText.IndexOf(normalizedQuote, StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        var start = map[index];
        var end = map[index + normalizedQuote.Length - 1] + 1;
        return (start, end - start);
    }

    /// <summary>Normalized text and, for each of its characters, the index of the character it came from.</summary>
    private static (string Text, List<int> Map) Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        var map = new List<int>(text.Length);
        var previousWasSpace = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i] switch
            {
                '“' or '”' or '„' or '‟' or '«' or '»' => '"',
                '‘' or '’' or '‚' or '‛' => '\'',
                '–' or '—' or '‑' => '-',
                var other when char.IsWhiteSpace(other) => ' ',
                var other => other,
            };

            if (c == ' ' && previousWasSpace)
            {
                continue;
            }

            previousWasSpace = c == ' ';
            builder.Append(c);
            map.Add(i);
        }

        return (builder.ToString(), map);
    }
}
