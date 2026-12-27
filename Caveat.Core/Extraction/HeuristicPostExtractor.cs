using System.Text;
using System.Text.RegularExpressions;

namespace Caveat.Core;

/// <summary>
/// Turns OCR output into candidate blocks for the user to pick from. Blocks come from geometry; the few text
/// heuristics here only decide where to cut and which blocks to preselect. They never decide what the post is:
/// the returned post marks the guess as <see cref="BlockKind.Body"/> and everything else as <see cref="BlockKind.Other"/>.
/// </summary>
public sealed partial class HeuristicPostExtractor(IOcrEngine ocr, ExtractionThresholds thresholds) : IPostExtractor
{
    /// <summary>A vertical gap larger than this multiple of the median line height starts a new block.</summary>
    private const float BlockGapFactor = 0.8f;

    /// <summary>The preselection does not continue over a gap larger than this: what follows is usually media or a card.</summary>
    private const float MediaGapFactor = 2.0f;

    private enum LineKind { Text, Header, Meta }

    public async Task<ExtractionResult> ExtractAsync(Stream image, CancellationToken cancellationToken)
    {
        var page = await ocr.RecognizeAsync(image, cancellationToken).ConfigureAwait(false);
        return page is null ? Fail(ExtractionFailureReason.UnreadableImage) : Segment(page);
    }

    public ExtractionResult Segment(OcrPage page)
    {
        var lines = page.Lines
            .Select(l => l.Words.Where(w => !IsNoise(w)).ToList())
            .Where(words => words.Count > 0)
            .Select(words => new Line(words))
            .OrderBy(l => l.Top)
            .ThenBy(l => l.Left)
            .ToList();

        if (lines.Count == 0)
        {
            return Fail(ExtractionFailureReason.NoText);
        }

        var heights = lines.Select(l => l.Height).Order().ToList();
        var medianHeight = heights[heights.Count / 2];

        // Cut into blocks: at larger vertical gaps, and around post headers and counter rows so that
        // the user can pick the text without them even when they sit tightly together.
        var groups = new List<Group>();
        foreach (var line in lines)
        {
            var kind = Classify(line);
            var last = groups.Count > 0 ? groups[^1] : null;
            if (last is null || last.Kind != kind || Gap(last.Lines[^1], line) > BlockGapFactor * medianHeight)
            {
                groups.Add(last = new Group(kind));
            }

            last.Lines.Add(line);
        }

        var candidates = groups
            .Where(g => g.Kind == LineKind.Text && g.WordCount >= thresholds.MinBodyWords)
            .ToList();
        if (candidates.Count == 0)
        {
            return Fail(ExtractionFailureReason.NoText);
        }

        var readable = candidates.Where(g => g.MeanConfidence >= thresholds.MinMeanBodyConfidence).ToHashSet();
        if (readable.Count == 0)
        {
            return Fail(ExtractionFailureReason.LowConfidence);
        }

        var suggested = Suggest(groups, readable, medianHeight);
        var blocks = groups
            .Select((g, i) => Build(suggested.Contains(i) ? BlockKind.Body : BlockKind.Other, g.Lines))
            .ToList();

        var suggestedTokens = suggested.SelectMany(i => groups[i].Lines).SelectMany(l => l.Words).ToList();
        var czechWords = suggestedTokens.Count(t => t.Language is "ces" or "cs");
        var englishWords = suggestedTokens.Count(t => t.Language is "eng" or "en");
        var language = LanguageDetector.Detect(
            string.Join(' ', suggestedTokens.Select(t => t.Text)),
            fallback: czechWords > englishWords ? "cs" : "en");

        return new ExtractionResult.Success(new ExtractedPost(language, blocks));
    }

    /// <summary>
    /// The guess: the first readable text block under the first post header and the paragraphs that directly
    /// follow it. Without a header, the readable block with the most words.
    /// </summary>
    private static HashSet<int> Suggest(List<Group> groups, HashSet<Group> readable, float medianHeight)
    {
        var start = -1;
        var firstHeader = groups.FindIndex(g => g.Kind == LineKind.Header);
        if (firstHeader >= 0)
        {
            for (var i = firstHeader + 1; i < groups.Count && groups[i].Kind != LineKind.Header; i++)
            {
                if (readable.Contains(groups[i]))
                {
                    start = i;
                    break;
                }
            }
        }

        if (start < 0)
        {
            start = groups.IndexOf(readable.MaxBy(g => g.WordCount)!);
        }

        var suggested = new HashSet<int> { start };
        for (var i = start + 1; i < groups.Count; i++)
        {
            if (!readable.Contains(groups[i])
                || Gap(groups[i - 1].Lines[^1], groups[i].Lines[0]) > MediaGapFactor * medianHeight)
            {
                break;
            }

            suggested.Add(i);
        }

        return suggested;
    }

    private LineKind Classify(Line line) =>
        IsHeader(line) ? LineKind.Header
        : IsMeta(line) ? LineKind.Meta
        : LineKind.Text;

    private static ExtractionResult Fail(ExtractionFailureReason reason) =>
        new ExtractionResult.Failed(new ExtractionFailure(reason));

    private static float Gap(Line upper, Line lower) => lower.Top - upper.Bottom;

    /// <summary>Icons and avatars come out of OCR as stray symbols with low confidence; they are not text.</summary>
    private bool IsNoise(OcrToken token) =>
        string.IsNullOrWhiteSpace(token.Text)
        || (token.Confidence < thresholds.UncertainWordConfidence && !token.Text.Any(char.IsLetterOrDigit));

    /// <summary>Three or more letters and no digit: a word of a sentence, not a counter.</summary>
    private static bool IsRealWord(string token) =>
        token.Count(char.IsLetter) >= 3 && !token.Any(char.IsDigit) && !UnitRegex().IsMatch(token);

    /// <summary>
    /// "Display Name @handle · 2h", or a handle alone on its line: the header of a post, not a mention in a sentence.
    /// OCR often reads "@" as "©" and "·" as other punctuation, and turns the icons next to it into junk,
    /// so this is lenient. A wrong cut only costs the user one more tap.
    /// </summary>
    private bool IsHeader(Line line)
    {
        for (var i = 0; i < line.Words.Count; i++)
        {
            if (!HandleRegex().IsMatch(line.Words[i].Text))
            {
                continue;
            }

            var after = line.Words.Skip(i + 1).ToList();
            if (i == 0)
            {
                return after.Count <= 1;
            }

            return after.Count == 0
                || after[0].Text == "·"
                || (after.Count <= 3 && !after.Any(w => w.Confidence >= thresholds.UncertainWordConfidence && IsRealWord(w.Text)));
        }

        return false;
    }

    /// <summary>Timestamp line, metrics line ("12 Reposts 3 Likes") or a row of bare counters under the post.</summary>
    private static bool IsMeta(Line line)
    {
        var text = line.Text;
        if (TimeRegex().IsMatch(text) && (text.Contains('·') || YearRegex().IsMatch(text)))
        {
            return true;
        }

        if (MetricRegex().IsMatch(text))
        {
            return true;
        }

        // The action row: several numbers between icons that OCR turns into junk ("20 01152 O75 ii 43tis.").
        return line.Words.Count(w => w.Text.Any(char.IsDigit)) >= 2
            && !line.Words.Any(w => IsRealWord(w.Text));
    }

    private static PostBlock Build(BlockKind kind, IEnumerable<Line> lines)
    {
        var text = new StringBuilder();
        var words = new List<OcrWord>();
        foreach (var token in lines.SelectMany(l => l.Words))
        {
            if (text.Length > 0)
            {
                text.Append(' ');
            }

            words.Add(new OcrWord(token.Text, text.Length, token.Text.Length, token.Confidence, token.Bounds));
            text.Append(token.Text);
        }

        return new PostBlock(kind, text.ToString(), words);
    }

    [GeneratedRegex(@"^[@©][A-Za-z0-9_]{2,15}[.:,;·…]*$")]
    private static partial Regex HandleRegex();

    [GeneratedRegex(@"\b\d{1,2}:\d{2}\b")]
    private static partial Regex TimeRegex();

    [GeneratedRegex(@"\b20\d{2}\b")]
    private static partial Regex YearRegex();

    // A count directly followed by a metric word ("12K Views"), so that "if you like" in a sentence does not match.
    [GeneratedRegex(@"\d[\d.,]*\s?(K|M|tis\.?|mil\.?)?\s+(views?|reposts?|retweets?|quotes?|likes?|bookmarks?|zobrazení|repost[yůu]|citac[eí]|líbí|záložk\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MetricRegex();

    [GeneratedRegex(@"^(tis|mil)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnitRegex();

    private sealed class Group(LineKind kind)
    {
        public LineKind Kind { get; } = kind;

        public List<Line> Lines { get; } = [];

        public int WordCount => Lines.Sum(l => l.Words.Count(w => w.Text.Any(char.IsLetter)));

        public float MeanConfidence => Lines.SelectMany(l => l.Words).Average(w => w.Confidence);
    }

    private sealed class Line
    {
        public Line(IReadOnlyList<OcrToken> words)
        {
            Words = words;
            Top = words.Min(w => w.Bounds.Y);
            Bottom = words.Max(w => w.Bounds.Y + w.Bounds.Height);
            Left = words.Min(w => w.Bounds.X);
            Text = string.Join(' ', words.Select(w => w.Text));
        }

        public IReadOnlyList<OcrToken> Words { get; }

        public float Top { get; }

        public float Bottom { get; }

        public float Left { get; }

        public string Text { get; }

        public float Height => Bottom - Top;
    }
}
