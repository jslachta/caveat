using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Caveat.Core;

namespace Caveat.Eval;

/// <summary>
/// Labels sentences for training with a classifier on this machine (a local LLM as an annotator).
/// Input: JSON lines with "id", "text" and "lang". Output: JSON lines with "id" and "types" (canonical type ids).
/// Appends to the output and skips ids already in it, so an interrupted run resumes.
/// </summary>
public static class Labeling
{
    public static async Task<int> RunAsync(IClassifier classifier, string inputPath, string outputPath)
    {
        var done = new HashSet<string>(StringComparer.Ordinal);
        if (File.Exists(outputPath))
        {
            foreach (var line in File.ReadLines(outputPath).Where(l => l.Length > 0))
            {
                done.Add(JsonNode.Parse(line)!["id"]!.GetValue<string>());
            }
        }

        var rows = File.ReadLines(inputPath)
            .Where(l => l.Length > 0)
            .Select(l => JsonNode.Parse(l)!)
            .Where(r => !done.Contains(r["id"]!.GetValue<string>()))
            .ToList();
        Console.WriteLine($"Labeling {rows.Count} sentences ({done.Count} already done) into {outputPath}");

        await using var writer = new StreamWriter(outputPath, append: true);
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < rows.Count; i++)
        {
            var id = rows[i]["id"]!.GetValue<string>();
            var post = PostComposer.FromText(rows[i]["text"]!.GetValue<string>())
                with { Language = rows[i]["lang"]?.GetValue<string>() ?? "cs" };
            var findings = await classifier.ClassifyAsync(post, CancellationToken.None);
            var types = findings.Select(f => SentenceMetrics.CanonicalType(f.TypeId)).Distinct().Order().ToArray();
            await writer.WriteLineAsync(JsonSerializer.Serialize(new { id, types }));
            await writer.FlushAsync();
            if ((i + 1) % 100 == 0)
            {
                Console.WriteLine($"{i + 1}/{rows.Count}, {watch.Elapsed.TotalSeconds / (i + 1):F2} s per sentence");
            }
        }

        Console.WriteLine($"Done: {rows.Count} sentences in {watch.Elapsed.TotalMinutes:F1} min.");
        return 0;
    }
}
