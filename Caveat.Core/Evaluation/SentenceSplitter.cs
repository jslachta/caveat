using System.Text.RegularExpressions;

namespace Caveat.Core;

/// <summary>A sentence inside a block text.</summary>
public readonly record struct SentenceSpan(int Start, int Length);

/// <summary>
/// Splits a block into sentences for the sentence classifier. Follows the rules of training/src/sentences.py:
/// a sentence ends at . ! ? or … (also repeated, also followed by a closing quote or bracket) when whitespace
/// and an uppercase letter, digit or opening quote follow, unless the dot belongs to a known abbreviation,
/// a single initial, or (in Czech) an ordinal number before a lowercase word. A line break always ends a sentence.
/// </summary>
public static partial class SentenceSplitter
{
    private static readonly HashSet<string> CzechAbbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "např", "tzv", "tj", "tzn", "mj", "apod", "atd", "aj", "resp", "popř", "příp", "cca", "č", "čl", "odst",
        "písm", "str", "s", "r", "sv", "tis", "mil", "mld", "kč", "hod", "min", "p", "pí", "pan", "ing", "mgr",
        "mudr", "judr", "phdr", "rndr", "doc", "prof", "dr", "bc", "ph", "csc", "st", "ml", "vs", "srov", "viz",
        "zák", "sb", "ust", "bod", "obr", "tab", "roč", "ul", "nám", "tel", "max", "zn", "pozn", "angl",
    };

    private static readonly HashSet<string> EnglishAbbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "mr", "mrs", "ms", "dr", "prof", "sr", "jr", "st", "vs", "etc", "e.g", "i.e", "no", "nos", "vol", "fig",
        "inc", "ltd", "co", "corp", "gen", "col", "lt", "sgt", "capt", "rev", "hon", "rt", "gov", "sen", "rep",
        "jan", "feb", "mar", "apr", "jun", "jul", "aug", "sep", "sept", "oct", "nov", "dec", "a.m", "p.m", "u.s",
        "u.k", "approx", "dept", "est", "min", "max", "mt", "ph", "cf", "p", "pp", "para", "art", "sec",
    };

    [GeneratedRegex("""([.!?…]+["'“”’)\]]*)([^\S\n]+)(?=["'„“‘(\[]?[A-ZÁČĎÉĚÍŇÓŘŠŤÚŮÝŽ0-9])""")]
    private static partial Regex Boundary();

    [GeneratedRegex(@"([\w.]+)$")]
    private static partial Regex LastWord();

    public static IReadOnlyList<SentenceSpan> Split(string text, string language)
    {
        var abbreviations = language == "cs" ? CzechAbbreviations : EnglishAbbreviations;
        var sentences = new List<SentenceSpan>();

        var lineStart = 0;
        while (lineStart <= text.Length)
        {
            var lineEnd = text.IndexOf('\n', lineStart);
            if (lineEnd < 0)
            {
                lineEnd = text.Length;
            }

            SplitLine(text, lineStart, lineEnd, language, abbreviations, sentences);
            lineStart = lineEnd + 1;
        }

        return sentences;
    }

    private static void SplitLine(
        string text, int lineStart, int lineEnd, string language, HashSet<string> abbreviations, List<SentenceSpan> sentences)
    {
        var line = text[lineStart..lineEnd];
        var start = 0;
        foreach (Match match in Boundary().Matches(line))
        {
            var mark = match.Groups[1];
            if (mark.Value[0] == '.')
            {
                var word = LastWord().Match(line[start..mark.Index]).Value;
                var bare = word.TrimEnd('.');
                var following = match.Index + match.Length < line.Length ? line[match.Index + match.Length] : ' ';
                if (abbreviations.Contains(bare) || abbreviations.Contains(word))
                {
                    continue;
                }

                if (word.Length == 1 && char.IsLetter(word[0]) && char.IsUpper(word[0]))
                {
                    continue; // initial: "J. Novák"
                }

                if (language == "cs" && word.Length > 0 && word.All(char.IsDigit) && !char.IsUpper(following))
                {
                    continue; // ordinal: "14. listopadu", "1. máj"
                }
            }

            Add(line, lineStart, start, mark.Index + mark.Length, sentences);
            start = match.Index + match.Length;
        }

        Add(line, lineStart, start, line.Length, sentences);
    }

    private static void Add(string line, int lineStart, int start, int end, List<SentenceSpan> sentences)
    {
        while (start < end && char.IsWhiteSpace(line[start]))
        {
            start++;
        }

        while (end > start && char.IsWhiteSpace(line[end - 1]))
        {
            end--;
        }

        if (end > start)
        {
            sentences.Add(new SentenceSpan(lineStart + start, end - start));
        }
    }
}
