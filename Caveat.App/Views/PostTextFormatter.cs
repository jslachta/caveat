using Caveat.Core;

namespace Caveat.App.Views;

/// <summary>A passage to highlight in a block, with the number shown in front of it.</summary>
internal readonly record struct Highlight(int Number, int Start, int Length, bool IsSelected)
{
    public int End => Start + Length;
}

internal static class PostTextFormatter
{
    private const float HighlightAlpha = 0.25f;
    private const float SelectedHighlightAlpha = 0.6f;

    /// <summary>
    /// Builds the text of a block. Words below the OCR confidence threshold are underlined and muted.
    /// Highlighted passages get a background in the warning color and their number in front; passages may overlap.
    /// </summary>
    public static FormattedString Build(
        PostBlock block,
        float uncertainWordConfidence,
        IReadOnlyList<Highlight>? highlights = null)
    {
        highlights ??= [];
        var muted = ResourceColor("Gray500");
        var warning = ResourceColor("Warning");
        var uncertain = block.Words.Where(w => w.Confidence < uncertainWordConfidence).ToList();

        // Cut the text wherever the formatting can change.
        var cuts = new SortedSet<int> { 0, block.Text.Length };
        foreach (var word in uncertain)
        {
            cuts.Add(word.Start);
            cuts.Add(word.Start + word.Length);
        }

        foreach (var highlight in highlights)
        {
            cuts.Add(highlight.Start);
            cuts.Add(highlight.End);
        }

        var formatted = new FormattedString();
        var points = cuts.Where(c => c >= 0 && c <= block.Text.Length).ToList();
        for (var i = 0; i < points.Count - 1; i++)
        {
            var (start, end) = (points[i], points[i + 1]);

            foreach (var highlight in highlights.Where(h => h.Start == start))
            {
                formatted.Spans.Add(new Span
                {
                    Text = $" {highlight.Number} ",
                    FontAttributes = FontAttributes.Bold,
                    BackgroundColor = warning,
                    TextColor = Colors.White,
                });
            }

            var span = new Span { Text = block.Text[start..end] };

            var covering = highlights.Where(h => h.Start <= start && end <= h.End).ToList();
            if (covering.Count > 0)
            {
                span.BackgroundColor = warning.WithAlpha(covering.Any(h => h.IsSelected) ? SelectedHighlightAlpha : HighlightAlpha);
            }

            if (uncertain.Any(w => w.Start <= start && end <= w.Start + w.Length))
            {
                span.TextDecorations = TextDecorations.Underline;
                span.TextColor = muted;
            }

            formatted.Spans.Add(span);
        }

        return formatted;
    }

    public static Color ResourceColor(string key) =>
        Application.Current is { } app && app.Resources.TryGetValue(key, out var value) && value is Color color
            ? color
            : Colors.Gray;
}
