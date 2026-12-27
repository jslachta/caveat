using System.Globalization;
using Caveat.Core;
using Caveat.Eval;

// Usage: Caveat.Eval [dataset directory] [--tessdata <dir>] [--tesseract <program>] [--refresh-ocr]
//                    [--classifier rules|llm|encoder] [--model <file.gguf>] [--prompts <dir>] [--encoder <dir>]
//                    [--verbose]
//                    [--label <sentences.jsonl> <labels.jsonl>]   label training sentences instead of measuring
//                    [--score <sentences.txt>]                    print the encoder's scores of sentences, one per line
// Run from the repository root. Exit code: 0 ok, 1 wrong usage, 2 problems in the dataset.

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var datasetDirectory = Path.Combine("eval", "dataset");
var tessdataDirectory = Path.Combine("Caveat.App", "tessdata", "fast");
var tesseractProgram = "tesseract";
var refreshOcr = false;
var verbose = false;
var fullPrompt = false;
var classifierName = "rules";
string? modelPath = null;
string? promptDirectory = null;
string? labelInput = null;
string? labelOutput = null;
string? scoreInput = null;
var encoderDirectory = Path.Combine("Caveat.App", "Resources", "Raw", "encoder");

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--tessdata" when i + 1 < args.Length:
            tessdataDirectory = args[++i];
            break;
        case "--tesseract" when i + 1 < args.Length:
            tesseractProgram = args[++i];
            break;
        case "--refresh-ocr":
            refreshOcr = true;
            break;
        case "--verbose":
            verbose = true;
            break;
        case "--full-prompt":
            fullPrompt = true;
            break;
        case "--classifier" when i + 1 < args.Length:
            classifierName = args[++i];
            break;
        case "--encoder" when i + 1 < args.Length:
            encoderDirectory = args[++i];
            break;
        case "--model" when i + 1 < args.Length:
            modelPath = args[++i];
            break;
        case "--prompts" when i + 1 < args.Length:
            promptDirectory = args[++i];
            break;
        case "--label" when i + 2 < args.Length:
            labelInput = args[++i];
            labelOutput = args[++i];
            break;
        case "--score" when i + 1 < args.Length:
            scoreInput = args[++i];
            break;
        case var option when option.StartsWith('-'):
            Console.Error.WriteLine($"Unknown or incomplete option: {option}");
            return 1;
        default:
            datasetDirectory = args[i];
            break;
    }
}

if (scoreInput is null && !Directory.Exists(datasetDirectory))
{
    Console.Error.WriteLine($"Dataset directory not found: {Path.GetFullPath(datasetDirectory)}");
    return 1;
}

// The classifier being measured: the model-free rules, or the LLM with a GGUF file on this machine.
IClassifier[] classifiers;
switch (classifierName)
{
    // The sentence classifier the app ships (or another trained copy): encoder, tokenizer and heads.json in one directory.
    // Every head is measured, also one the app cannot name yet.
    case "encoder" when File.Exists(Path.Combine(encoderDirectory, "heads.json")):
        var heads = HeadsFile.Parse(File.ReadAllText(Path.Combine(encoderDirectory, "heads.json")));
        var encoderFiles = new EncoderHeadsFiles(
            Path.GetFullPath(Path.Combine(encoderDirectory, "encoder.int8.onnx")),
            Path.GetFullPath(Path.Combine(encoderDirectory, "sentencepiece.bpe.model")));
        var encoder = new EncoderHeadsClassifier(
            _ => Task.FromResult(encoderFiles),
            path => new XlmRobertaTokenizer(path),
            heads,
            id => (new LocalizedText(id, id), new LocalizedText(id, id)),
            EncoderHeadsOptions.Default);
        if (scoreInput is not null)
        {
            return await Scoring.RunAsync(encoder, heads, scoreInput);
        }

        classifiers = [encoder];
        break;

    case "encoder":
        Console.Error.WriteLine($"--classifier encoder needs heads.json in {Path.GetFullPath(encoderDirectory)} (or pass --encoder <dir>).");
        return 1;

    case "rules":
        classifiers = [new RuleBasedClassifier()];
        break;

    case "llm" when modelPath is not null && File.Exists(modelPath):
        classifiers =
        [
            new LlmClassifier(
                Path.GetFullPath(modelPath),
                LlmOptions.Default with { ReuseInstructions = !fullPrompt, PromptDirectory = promptDirectory },
                verbose ? new ConsoleLogger<LlmClassifier>(Microsoft.Extensions.Logging.LogLevel.Debug) : null),
        ];
        break;

    case "llm":
        Console.Error.WriteLine("--classifier llm needs --model <path to an existing .gguf file>.");
        return 1;

    default:
        Console.Error.WriteLine($"Unknown classifier '{classifierName}'. Use 'rules', 'llm' or 'encoder'.");
        return 1;
}

if (scoreInput is not null)
{
    Console.Error.WriteLine("--score needs --classifier encoder.");
    return 1;
}

if (labelInput is not null)
{
    return await Labeling.RunAsync(classifiers[0], labelInput, labelOutput!);
}

var thresholds = ExtractionThresholds.Default;
var evaluator = new PostEvaluator(classifiers, thresholds);

var errors = new List<string>();
var samples = Dataset.Load(datasetDirectory, errors);
var ocr = new TesseractCli(tesseractProgram, Path.GetFullPath(tessdataDirectory));

var extraction = new List<ExtractionScore>();
var counts = new Dictionary<string, TypeCounts>(StringComparer.Ordinal);
var classified = 0;
var sentenceCounts = new Dictionary<string, Dictionary<string, SentenceCounts>>(StringComparer.Ordinal);
var sentenceSamples = new Dictionary<string, int>(StringComparer.Ordinal);
var notAnnotated = 0;
var notBlind = 0;

foreach (var sample in samples)
{
    if (sample.Image is not null)
    {
        var imagePath = Path.Combine(Path.GetDirectoryName(sample.Path) ?? string.Empty, sample.Image);
        var page = ocr.Recognize(imagePath, refreshOcr, out var problem);
        if (page is null)
        {
            errors.Add($"{sample.Name}: OCR not available: {problem}");
        }
        else
        {
            extraction.Add(await ExtractionMetrics.ScoreAsync(sample, page, thresholds));
        }
    }

    if (sample.Format == 2)
    {
        if (sample.Unreadable is not null)
        {
            continue;
        }

        // Not labeled yet: empty labels would read as "no" everywhere. Not blind: kept out of the numbers.
        if (!sample.IsAnnotated || sample.Sentences.Count == 0)
        {
            notAnnotated++;
            continue;
        }

        if (!sample.Blind)
        {
            notBlind++;
            continue;
        }

        var fired = await SentenceMetrics.ScoreAsync(sample, evaluator, sentenceCounts);
        sentenceSamples[sample.Stratum!] = sentenceSamples.GetValueOrDefault(sample.Stratum!) + 1;
        if (verbose)
        {
            Console.WriteLine($"[{sample.Name}] {sample.Stratum}");
            for (var i = 0; i < fired.Count; i++)
            {
                var labels = string.Join(", ", sample.Sentences[i].Labels.Where(l => l.Value != "no").Select(l => $"{l.Key}={l.Value}"));
                Console.WriteLine($"    {i + 1,2}. fired: {(fired[i].Count == 0 ? "-" : string.Join(", ", fired[i]))} | labels: {(labels.Length == 0 ? "-" : labels)}");
            }
        }

        continue;
    }

    if (sample.Unreadable is null)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var reported = await ClassificationMetrics.ScoreAsync(sample, evaluator, counts);
        classified++;

        if (verbose)
        {
            Console.WriteLine($"[{sample.Name}] {watch.Elapsed.TotalSeconds:F1} s, {reported.Count} reported");
            foreach (var line in reported)
            {
                Console.WriteLine($"    {line}");
            }

            if (classifiers.OfType<LlmClassifier>().FirstOrDefault()?.LastTimings is { } t)
            {
                Console.WriteLine(
                    $"    load {t.LoadSeconds:F1} s | post {t.PromptTokens} tokens in {t.PromptSeconds:F1} s | answer {t.AnswerTokens} tokens in {t.AnswerSeconds:F1} s | {t.Threads} threads");
            }
        }
    }
}

Console.WriteLine($"Dataset:     {Path.GetFullPath(datasetDirectory)}");
Console.WriteLine($"Samples:     {samples.Count}");
Console.WriteLine($"Classifiers: {string.Join(", ", classifiers.Select(c => $"{c.Descriptor.Id} {c.Descriptor.Version}"))}");
Console.WriteLine(
    $"Thresholds:  uncertain word < {thresholds.UncertainWordConfidence}, body mean < {thresholds.MinMeanBodyConfidence}, body words < {thresholds.MinBodyWords}");

PrintExtraction(extraction);
PrintClassification(counts, classifiers, classified);
PrintSentences(sentenceCounts, sentenceSamples, notAnnotated, notBlind);

if (errors.Count > 0)
{
    Console.WriteLine();
    Console.WriteLine($"DATASET PROBLEMS ({errors.Count})");
    foreach (var error in errors)
    {
        Console.WriteLine($"  {error}");
    }

    return 2;
}

return 0;

static string Percent(double? value) => value is null ? "    n/a" : $"{value.Value * 100,6:F1}%";

static void PrintExtraction(List<ExtractionScore> scores)
{
    Console.WriteLine();
    Console.WriteLine($"EXTRACTION ({scores.Count} samples with an image)");
    if (scores.Count == 0)
    {
        return;
    }

    var width = Math.Max(6, scores.Max(s => s.Sample.Length));
    Console.WriteLine($"  {"sample".PadRight(width)}  {"expected",-15}  {"actual",-15}  {"CER sugg.",9}  {"CER best",9}  taps");
    foreach (var s in scores)
    {
        Console.WriteLine(
            $"  {s.Sample.PadRight(width)}  {s.ExpectedOutcome,-15}  {s.ActualOutcome,-15}    {Percent(s.SuggestionCer)}    {Percent(s.BestCer)}  {s.Taps?.ToString() ?? "-",4}");
    }

    var read = scores.Where(s => s.SuggestionCer is not null).ToList();
    Console.WriteLine();
    Console.WriteLine($"  Outcome correct (read vs. failure reason): {scores.Count(s => s.OutcomeIsCorrect)}/{scores.Count}");
    if (read.Count > 0)
    {
        Console.WriteLine($"  Mean CER of the preselected text:          {Percent(read.Average(s => s.SuggestionCer!.Value)).Trim()}");
        Console.WriteLine($"  Mean CER of the best possible selection:   {Percent(read.Average(s => s.BestCer!.Value)).Trim()}");
        Console.WriteLine($"  Preselection needed no change:             {read.Count(s => s.Taps == 0)}/{read.Count}");
        Console.WriteLine($"  Mean taps to fix the preselection:         {read.Average(s => s.Taps!.Value):F2}");
    }
}

static void PrintSentences(
    Dictionary<string, Dictionary<string, SentenceCounts>> counts,
    Dictionary<string, int> samples,
    int notAnnotated,
    int notBlind)
{
    Console.WriteLine();
    Console.WriteLine(
        $"SENTENCES (format 2: {samples.Values.Sum()} annotated blind samples; left out: {notAnnotated} not annotated, {notBlind} not blind)");
    Console.WriteLine("  strict: \"unsure\" counts as no; lenient: as yes. Precision with a 95% Wilson interval.");

    foreach (var stratum in Dataset.Strata.Where(counts.ContainsKey))
    {
        var types = counts[stratum];
        Console.WriteLine();
        Console.WriteLine($"  {stratum} ({samples[stratum]} samples, {types.Values.First().Sentences} sentences)");
        Console.WriteLine("  type             yes unsure fired per100  TP  FP  FN  precision [95% CI]       recall  | lenient: precision  recall");
        foreach (var (type, c) in types.OrderBy(t => Dataset.Types.Contains(t.Key) ? Dataset.Types.ToList().IndexOf(t.Key) : 99))
        {
            var (tp, fp, fn) = c.Strict;
            var (ltp, _, lfn) = c.Lenient;
            var ci = SentenceMetrics.Wilson(tp, c.Fired);
            var interval = ci is null ? "".PadRight(15) : $"[{ci.Value.Low * 100,5:F1}–{ci.Value.High * 100,5:F1}%]";
            Console.WriteLine(
                $"  {type,-15} {c.Yes,4} {c.Unsure,6} {c.Fired,5} {100.0 * c.Fired / c.Sentences,6:F1} {tp,3} {fp,3} {fn,3}  {Ratio(tp, c.Fired)} {interval}  {Ratio(tp, tp + fn)}  |         {Ratio(ltp, c.Fired)}  {Ratio(ltp, ltp + lfn)}");
        }
    }

    static string Ratio(int a, int b) => Percent(b == 0 ? null : (double)a / b);
}

static void PrintClassification(Dictionary<string, TypeCounts> counts, IClassifier[] classifiers, int classified)
{
    Console.WriteLine();
    Console.WriteLine($"CLASSIFICATION ({classified} samples, measured on the correct text)");

    // Show every type the classifiers know, even with no occurrence in the dataset.
    var types = classifiers
        .SelectMany(c => c.Descriptor.FindingTypes)
        .Select(t => SentenceMetrics.CanonicalType(t.Id))
        .Concat(counts.Keys)
        .Distinct()
        .Order(StringComparer.Ordinal)
        .ToList();

    var width = Math.Max(5, types.Max(t => t.Length));
    Console.WriteLine($"  {"type".PadRight(width)}    TP    FP    FN  precision   recall");

    var total = new TypeCounts();
    foreach (var type in types)
    {
        var c = counts.GetValueOrDefault(type) ?? new TypeCounts();
        total.TruePositives += c.TruePositives;
        total.FalsePositives += c.FalsePositives;
        total.FalseNegatives += c.FalseNegatives;
        PrintRow(type.PadRight(width), c);
    }

    PrintRow("total".PadRight(width), total);

    static void PrintRow(string label, TypeCounts c) =>
        Console.WriteLine(
            $"  {label}  {c.TruePositives,4}  {c.FalsePositives,4}  {c.FalseNegatives,4}    {Percent(c.Precision)}  {Percent(c.Recall)}");
}
