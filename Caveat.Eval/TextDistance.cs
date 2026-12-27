namespace Caveat.Eval;

public static class TextDistance
{
    /// <summary>Whitespace differences (line breaks, double spaces) are not reading errors.</summary>
    public static string Normalize(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Levenshtein distance: the number of inserted, deleted or replaced characters.</summary>
    public static int Levenshtein(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var substitution = previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                current[j] = Math.Min(substitution, Math.Min(previous[j], current[j - 1]) + 1);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    /// <summary>Character error rate of <paramref name="actual"/> against <paramref name="expected"/>, after whitespace normalization.</summary>
    public static double CharacterErrorRate(string expected, string actual)
    {
        var reference = Normalize(expected);
        return reference.Length == 0
            ? (Normalize(actual).Length == 0 ? 0 : 1)
            : (double)Levenshtein(reference, Normalize(actual)) / reference.Length;
    }
}
