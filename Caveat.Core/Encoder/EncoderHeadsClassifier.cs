using System.Diagnostics;

namespace Caveat.Core;

/// <summary>Where the files of the sentence classifier are. Resolved lazily; the app copies them out of its package.</summary>
public sealed record EncoderHeadsFiles(string EncoderPath, string TokenizerPath);

public sealed record EncoderHeadsOptions
{
    public int Threads { get; init; } = CpuTopology.FastCoreCount();

    /// <summary>Shorter sentences are not classified: too little text to judge.</summary>
    public int MinWords { get; init; } = 2;

    /// <summary>
    /// How far below the threshold a sentence still counts as a near miss. On the Czech training sentences 1.5 % of
    /// them are that near, and about half of those have the technique according to the labels.
    /// </summary>
    public float NearMissMargin { get; init; } = 0.10f;

    public static EncoderHeadsOptions Default { get; } = new();
}

/// <summary>Where the time of the last evaluation went, for the manual measurements.</summary>
public sealed record EncoderHeadsTimings(double LoadSeconds, int Sentences, int Tokens, double EvaluateSeconds, int Threads);

/// <summary>
/// Sentence classifier: post → sentences → token ids (<see cref="ITokenizer"/>) → vector (<see cref="SentenceEncoder"/>)
/// → score of each finding type against its threshold (<see cref="Head"/>). A finding is always a whole sentence.
/// </summary>
/// <param name="files">Resolves the model files; throws <see cref="ModelNotReadyException"/> when they are missing.</param>
/// <param name="openTokenizer">Creates the tokenizer that belongs to the encoder from the path to its file.</param>
/// <param name="describe">Localized name and explanation of a finding type; null for a type the app cannot name.</param>
public sealed class EncoderHeadsClassifier(
    Func<CancellationToken, Task<EncoderHeadsFiles>> files,
    Func<string, ITokenizer> openTokenizer,
    HeadsFile heads,
    Func<string, (LocalizedText Name, LocalizedText Explanation)?> describe,
    EncoderHeadsOptions options) : IClassifier, IDisposable
{
    public const string Id = "encoder";

    /// <summary>One evaluation at a time: the model is loaded once and each run already uses all fast cores.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IReadOnlyList<Head> _heads = [.. heads.Types.Where(h => describe(h.Id) is not null)];
    private Model? _model;

    private sealed record Model(ITokenizer Tokenizer, SentenceEncoder Encoder, double LoadSeconds);

    public ClassifierDescriptor Descriptor { get; } = new(
        Id,
        heads.Version,
        PostLanguages: ["cs", "en"],
        FindingTypes: [.. heads.Types
            .Select(h => (Head: h, Text: describe(h.Id)))
            .Where(x => x.Text is not null)
            .Select(x => new FindingType($"{Id}.{x.Head.Id}", x.Text!.Value.Name, x.Text.Value.Explanation))]);

    public EncoderHeadsTimings? LastTimings { get; private set; }

    public Task<IReadOnlyList<Finding>> ClassifyAsync(ExtractedPost post, CancellationToken cancellationToken) =>
        WithModelAsync(model => Classify(post, model, cancellationToken), cancellationToken);

    public Task<IReadOnlyList<NearMiss>> NearMissesAsync(ExtractedPost post, CancellationToken cancellationToken) =>
        WithModelAsync<IReadOnlyList<NearMiss>>(
            model =>
            [
                .. from s in Score(post, model, cancellationToken)
                   where s.Head.Threshold <= 1 // above 1 the type is switched off
                   let distance = s.Head.Threshold - s.Finding.Confidence
                   where distance > 0 && distance <= options.NearMissMargin
                   select new NearMiss(s.Finding, distance),
            ],
            cancellationToken);

    /// <summary>Loads the encoder ahead of the first evaluation.</summary>
    public Task WarmUpAsync(CancellationToken cancellationToken) => WithModelAsync(_ => true, cancellationToken);

    /// <summary>Score of every head for one sentence; used by the parity test.</summary>
    public Task<IReadOnlyDictionary<string, float>> ScoreSentenceAsync(string sentence, CancellationToken cancellationToken) =>
        WithModelAsync<IReadOnlyDictionary<string, float>>(
            model =>
            {
                var vector = model.Encoder.Encode(Tokenize(sentence, model));
                return heads.Types.ToDictionary(h => h.Id, h => h.Score(vector));
            },
            cancellationToken);

    public void Dispose()
    {
        _model?.Encoder.Dispose();
        _gate.Dispose();
    }

    private IReadOnlyList<Finding> Classify(ExtractedPost post, Model model, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        int sentences = 0, tokens = 0;
        var findings = Score(post, model, cancellationToken, count => (sentences, tokens) = (sentences + 1, tokens + count))
            .Where(s => s.Finding.Confidence >= s.Head.Threshold)
            .Select(s => s.Finding)
            .ToList();

        LastTimings = new EncoderHeadsTimings(model.LoadSeconds, sentences, tokens, watch.Elapsed.TotalSeconds, options.Threads);
        return findings;
    }

    /// <summary>Every sentence of the post with every head.</summary>
    private IEnumerable<(Head Head, Finding Finding)> Score(
        ExtractedPost post, Model model, CancellationToken cancellationToken, Action<int>? sentenceDone = null)
    {
        for (var blockIndex = 0; blockIndex < post.Blocks.Count; blockIndex++)
        {
            var text = post.Blocks[blockIndex].Text;
            foreach (var span in SentenceSplitter.Split(text, post.Language))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sentence = text.Substring(span.Start, span.Length);
                if (sentence.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length < options.MinWords)
                {
                    continue;
                }

                var ids = Tokenize(sentence, model);
                var vector = model.Encoder.Encode(ids);
                foreach (var head in _heads)
                {
                    yield return (head, new Finding($"{Id}.{head.Id}", blockIndex, span.Start, span.Length, head.Score(vector)));
                }

                sentenceDone?.Invoke(ids.Length);
            }
        }
    }

    /// <summary>Some encoders were trained with a fixed text in front of every sentence, such as "query: ".</summary>
    private long[] Tokenize(string sentence, Model model) =>
        model.Tokenizer.Encode(heads.Encoder.Prefix + sentence, heads.Encoder.MaxTokens);

    private async Task<T> WithModelAsync<T>(Func<Model, T> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_model is null)
            {
                var paths = await files(cancellationToken).ConfigureAwait(false);
                var watch = Stopwatch.StartNew();
                var tokenizer = openTokenizer(paths.TokenizerPath);
                var encoder = new SentenceEncoder(paths.EncoderPath, heads.Encoder, options.Threads);
                _model = new Model(tokenizer, encoder, watch.Elapsed.TotalSeconds);
            }

            return action(_model);
        }
        finally
        {
            _gate.Release();
        }
    }
}
