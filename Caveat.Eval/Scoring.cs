using Caveat.Core;

namespace Caveat.Eval;

/// <summary>
/// Prints the scores of single sentences, one per line of the input file, as a table separated by tabs.
/// A star marks a score that reaches the threshold, so the app would show the finding.
/// </summary>
public static class Scoring
{
    public static async Task<int> RunAsync(EncoderHeadsClassifier classifier, HeadsFile heads, string inputPath)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine(string.Join('\t', heads.Types.Select(t => $"{t.Id} (>= {t.Threshold:0.000})").Append("sentence")));
        foreach (var sentence in File.ReadLines(inputPath).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            var scores = await classifier.ScoreSentenceAsync(sentence, CancellationToken.None);
            var cells = heads.Types.Select(t => $"{scores[t.Id]:0.000}{(scores[t.Id] >= t.Threshold ? "*" : "")}");
            Console.WriteLine(string.Join('\t', cells.Append(sentence)));
        }

        return 0;
    }
}
