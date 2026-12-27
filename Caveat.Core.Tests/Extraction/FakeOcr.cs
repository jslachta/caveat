namespace Caveat.Core.Tests;

internal sealed class FakeOcrEngine(OcrPage? page) : IOcrEngine
{
    public Task<OcrPage?> RecognizeAsync(Stream image, CancellationToken cancellationToken) => Task.FromResult(page);
}

/// <summary>Builds a synthetic page: every line is 40 px high, normal line spacing is 10 px.</summary>
internal sealed class PageBuilder
{
    private const float LineHeight = 40;
    private const float LineSpacing = 10;
    private const float WordWidth = 80;

    private readonly List<OcrLine> _lines = [];
    private float _y = 20;

    public PageBuilder Line(string text, float confidence = 0.95f, string? language = null)
    {
        var x = 20f;
        var words = new List<OcrToken>();
        foreach (var raw in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            // A word prefixed with "~" was read with low confidence.
            var uncertain = raw.Length > 1 && raw[0] == '~';
            var word = uncertain ? raw[1..] : raw;
            words.Add(new OcrToken(word, uncertain ? 0.3f : confidence, new BoundingBox(x, _y, WordWidth, LineHeight), language));
            x += WordWidth + 10;
        }

        _lines.Add(new OcrLine(words, 0));
        _y += LineHeight + LineSpacing;
        return this;
    }

    /// <summary>Adds a blank line worth of vertical space.</summary>
    public PageBuilder Gap()
    {
        _y += LineHeight + LineSpacing;
        return this;
    }

    public OcrPage Build() => new(1080, (int)_y + 20, _lines);
}
