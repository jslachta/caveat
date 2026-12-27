using System.Text.Json;
using System.Text.Json.Serialization;

namespace Caveat.Eval;

/// <summary>
/// One labeled sample: a JSON file, optionally with a screenshot next to it; see eval/examples. Format 1 has expected
/// findings as quotes, format 2 has per-sentence labels. Fields that only record where the
/// text came from (source, account, reply_to, ...) are not read.
/// </summary>
public sealed record Sample
{
    /// <summary>1 when missing: findings as quotes. 2: sentences with labels.</summary>
    public int Format { get; init; } = 1;

    /// <summary>File name of the screenshot, relative to the JSON. Without it only classification is measured.</summary>
    public string? Image { get; init; }

    /// <summary>Language of the post: "cs" or "en".</summary>
    public string Language { get; init; } = "en";

    /// <summary>Correct text of the post, paragraphs separated by a newline.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Null, or the expected extraction failure: "NoText", "LowConfidence" or "UnreadableImage".</summary>
    public string? Unreadable { get; init; }

    /// <summary>Format 1: expected findings.</summary>
    public IReadOnlyList<ExpectedFinding> Findings { get; init; } = [];

    /// <summary>Format 2: natural, thread, targeted or hard.</summary>
    public string? Stratum { get; init; }

    /// <summary>Format 2: when the sample was labeled; a missing date means it is not annotated yet.</summary>
    public AnnotationInfo? Annotation { get; init; }

    /// <summary>Format 2: false when the annotator saw a model's output or the source's own highlighting first.</summary>
    public bool Blind { get; init; } = true;

    /// <summary>Format 2: the text split into sentences, each with its labels.</summary>
    public IReadOnlyList<LabeledSentence> Sentences { get; init; } = [];

    /// <summary>Set when loading: start of each sentence in <see cref="Text"/>.</summary>
    [JsonIgnore]
    public IReadOnlyList<int> SentenceStarts { get; init; } = [];

    public bool IsAnnotated => Annotation?.Date is not null;

    /// <summary>Set when loading: the JSON file this sample came from.</summary>
    public string Path { get; init; } = string.Empty;

    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>Finding type without the classifier prefix ("false-dilemma") and the verbatim passage from the text.</summary>
public sealed record ExpectedFinding(string Type, string Quote);

public sealed record AnnotationInfo
{
    public int Round { get; init; } = 1;

    public string? Date { get; init; }

    [JsonPropertyName("types_version")]
    public string? TypesVersion { get; init; }
}

/// <summary>One sentence of a format 2 sample. Labels: type id → "yes" or "unsure"; a missing type means "no".</summary>
public sealed record LabeledSentence
{
    public string Text { get; init; } = string.Empty;

    public Dictionary<string, string> Labels { get; init; } = [];

    /// <summary>The decision would differ with the surrounding text.</summary>
    public bool Context { get; init; }

    public string? Note { get; init; }
}

public static class Dataset
{
    /// <summary>Type ids of training/types.yaml, the only ones format 2 labels may use.</summary>
    public static readonly IReadOnlyList<string> Types = ["false_dilemma", "name_calling", "fear_appeal", "urgency"];

    public static readonly IReadOnlyList<string> Strata = ["natural", "thread", "targeted", "hard"];

    private static readonly string[] LabelValues = ["yes", "unsure", "no"];

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Loads all samples in a directory. Problems are collected in <paramref name="errors"/>, not thrown.</summary>
    public static List<Sample> Load(string directory, List<string> errors)
    {
        var samples = new List<Sample>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                var sample = JsonSerializer.Deserialize<Sample>(File.ReadAllText(path), Options)
                    ?? throw new JsonException("The file is empty.");
                sample = sample with
                {
                    Path = path,
                    Text = sample.Text.ReplaceLineEndings("\n").Trim(),
                };

                if (sample.Unreadable is null && sample.Text.Length == 0)
                {
                    errors.Add($"{sample.Name}: \"text\" is empty and \"unreadable\" is not set.");
                    continue;
                }

                foreach (var finding in sample.Findings.Where(f => !sample.Text.Contains(f.Quote, StringComparison.Ordinal)))
                {
                    errors.Add($"{sample.Name}: quote \"{finding.Quote}\" is not in \"text\" verbatim.");
                }

                if (sample.Format == 2)
                {
                    var problems = new List<string>();
                    sample = CheckFormat2(sample, problems);
                    errors.AddRange(problems.Select(p => $"{sample.Name}: {p}"));
                    if (problems.Count > 0)
                    {
                        continue;
                    }
                }
                else if (sample.Format != 1)
                {
                    errors.Add($"{sample.Name}: unknown \"format\" {sample.Format}.");
                    continue;
                }

                samples.Add(sample);
            }
            catch (JsonException ex)
            {
                errors.Add($"{System.IO.Path.GetFileName(path)}: {ex.Message}");
            }
        }

        return samples;
    }

    /// <summary>
    /// Checks a format 2 sample and finds where each sentence starts. The sentences must give back the text when
    /// joined with whitespace (a space or a newline), in order and without gaps.
    /// </summary>
    private static Sample CheckFormat2(Sample sample, List<string> problems)
    {
        if (sample.Findings.Count > 0)
        {
            problems.Add("\"findings\" is not used in format 2; label the sentences instead.");
        }

        if (sample.Stratum is null || !Strata.Contains(sample.Stratum))
        {
            problems.Add($"\"stratum\" must be one of {string.Join(", ", Strata)}.");
        }

        if (sample.Unreadable is not null)
        {
            return sample;
        }

        if (sample.Sentences.Count == 0)
        {
            if (sample.IsAnnotated)
            {
                problems.Add("annotated, but \"sentences\" is empty.");
            }

            return sample;
        }

        var starts = new List<int>();
        var text = sample.Text;
        var position = 0;
        for (var index = 0; index < sample.Sentences.Count; index++)
        {
            var sentence = sample.Sentences[index];
            var gap = position;
            while (position < text.Length && char.IsWhiteSpace(text[position]))
            {
                position++;
            }

            if (index > 0 && position == gap)
            {
                problems.Add($"sentence {index + 1} is not separated from the previous one by a space or a newline.");
                return sample;
            }

            if (sentence.Text.Length == 0
                || position + sentence.Text.Length > text.Length
                || string.CompareOrdinal(text, position, sentence.Text, 0, sentence.Text.Length) != 0)
            {
                problems.Add($"sentence {index + 1} (\"{Shorten(sentence.Text)}\") does not continue \"text\" at that point.");
                return sample;
            }

            starts.Add(position);
            position += sentence.Text.Length;

            foreach (var (type, value) in sentence.Labels)
            {
                if (!Types.Contains(type))
                {
                    problems.Add($"sentence {index + 1}: unknown type \"{type}\".");
                }

                if (!LabelValues.Contains(value))
                {
                    problems.Add($"sentence {index + 1}: label of \"{type}\" must be yes, unsure or no, not \"{value}\".");
                }
            }
        }

        if (text[position..].Trim().Length > 0)
        {
            problems.Add($"\"text\" continues after the last sentence: \"{Shorten(text[position..].Trim())}\".");
        }

        return sample with { SentenceStarts = starts };
    }

    private static string Shorten(string text) => text.Length <= 40 ? text : text[..40] + "…";
}
