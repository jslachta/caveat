using System.Diagnostics;
using System.Text;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;
using Caveat.Core;
using Microsoft.Extensions.Logging;

namespace Caveat.Eval;

public sealed record LlmOptions
{
    /// <summary>Tokens of the instructions, the post and the answer together.</summary>
    public uint ContextSize { get; init; } = 4096;

    /// <summary>Upper limit of the answer. An answer cut off by it is discarded as a whole.</summary>
    public int MaxTokens { get; init; } = 384;

    /// <summary>CPU threads: the number of fast cores. Slow cores in the mix make inference slower, not faster.</summary>
    public int Threads { get; init; } = CpuTopology.FastCoreCount();

    /// <summary>
    /// Evaluate the instructions once and keep them in the model's memory (fast), or evaluate the whole prompt
    /// for every post (slow; only to check that both give the same answers).
    /// </summary>
    public bool ReuseInstructions { get; init; } = true;

    /// <summary>Directory with the four prompt files to use instead of the embedded ones; null for the embedded.</summary>
    public string? PromptDirectory { get; init; }

    public static LlmOptions Default { get; } = new();
}

/// <summary>Where the time of the last classification went. For manual measurements, not for the user.</summary>
/// <param name="LoadSeconds">Loading the model and evaluating the instructions; zero when they were already in memory.</param>
public sealed record LlmTimings(
    double LoadSeconds,
    int PromptTokens,
    double PromptSeconds,
    int AnswerTokens,
    double AnswerSeconds,
    int Threads);

/// <summary>
/// Classifier backed by a local LLM (llama.cpp through LLamaSharp). The model never produces the explanation and
/// never a position: it returns the type and a verbatim quote, the code finds the quote in the text.
/// Kept only here, for comparison; the app does not use it.
/// </summary>
/// <remarks>
/// The instructions are the same for every post and much longer than a typical post. They are evaluated once and
/// kept in the model's memory; for each post only the post itself is evaluated on top of them.
/// </remarks>
public sealed class LlmClassifier(string modelPath, LlmOptions options, ILogger<LlmClassifier>? logger = null)
    : IClassifier, IDisposable
{
    private const string Id = "llm";
    private const string TextPlaceholder = "{{text}}";

    private readonly PromptSet _prompts = PromptSet.Load(options.PromptDirectory);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Session? _session;

    public ClassifierDescriptor Descriptor { get; } = new(
        Id,
        Version: "0.2",
        PostLanguages: ["cs", "en"],
        FindingTypes:
        [
            new FindingType(
                $"{Id}.false-dilemma",
                new LocalizedText("False dilemma", "Falešné dilema"),
                new LocalizedText(
                    "Presents only two options, although there may be more.",
                    "Nabízí jen dvě možnosti, i když jich může být víc.")),
            new FindingType(
                $"{Id}.labeling",
                new LocalizedText("Labeling", "Nálepkování"),
                new LocalizedText(
                    "Puts a label on people instead of giving an argument.",
                    "Označuje lidi nálepkou místo argumentu.")),
            new FindingType(
                $"{Id}.appeal-to-fear",
                new LocalizedText("Appeal to fear", "Apel na strach"),
                new LocalizedText(
                    "Persuades by evoking fear rather than by evidence.",
                    "Přesvědčuje vyvoláním strachu místo důkazů.")),
        ]);

    /// <summary>Timings of the most recent <see cref="ClassifyAsync"/>, summed over its blocks.</summary>
    public LlmTimings? LastTimings { get; private set; }

    public async Task<IReadOnlyList<Finding>> ClassifyAsync(ExtractedPost post, CancellationToken cancellationToken)
    {
        // One inference at a time: the model and its memory are shared.
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loadWatch = Stopwatch.StartNew();
            var wasLoaded = _session is not null;
            var session = await LoadAsync(cancellationToken).ConfigureAwait(false);
            var timings = new LlmTimings(wasLoaded ? 0 : loadWatch.Elapsed.TotalSeconds, 0, 0, 0, 0, options.Threads);

            var findings = new List<Finding>();
            for (var i = 0; i < post.Blocks.Count; i++)
            {
                var block = post.Blocks[i];
                if (block.Kind != BlockKind.Body || string.IsNullOrWhiteSpace(block.Text))
                {
                    continue;
                }

                var (answer, blockTimings) = await session
                    .InferAsync(block.Text, options.MaxTokens, options.ReuseInstructions, cancellationToken)
                    .ConfigureAwait(false);
                timings = timings with
                {
                    PromptTokens = timings.PromptTokens + blockTimings.PromptTokens,
                    PromptSeconds = timings.PromptSeconds + blockTimings.PromptSeconds,
                    AnswerTokens = timings.AnswerTokens + blockTimings.AnswerTokens,
                    AnswerSeconds = timings.AnswerSeconds + blockTimings.AnswerSeconds,
                };

                logger?.LogDebug("Model answer for block {Block}: {Answer}", i, answer);
                findings.AddRange(LlmResponseParser.Parse(answer, Id, i, block.Text));
            }

            LastTimings = timings;
            logger?.LogInformation("Classification timings: {Timings}", timings);
            return findings;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _session?.Dispose();
        _session = null;
    }

    /// <summary>Loads the model on first use and keeps it in memory for the lifetime of the classifier.</summary>
    private async Task<Session> LoadAsync(CancellationToken cancellationToken)
    {
        if (_session is not null)
        {
            return _session;
        }

        var watch = Stopwatch.StartNew();
        var parameters = new ModelParams(modelPath)
        {
            ContextSize = options.ContextSize,
            GpuLayerCount = 0,
            Threads = options.Threads,
            BatchThreads = options.Threads,
        };

        var weights = await LLamaWeights.LoadFromFileAsync(parameters, cancellationToken).ConfigureAwait(false);
        try
        {
            _session = await Session.CreateAsync(weights, parameters, _prompts, logger, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            weights.Dispose();
            throw;
        }

        logger?.LogInformation(
            "Model {Model} loaded and instructions evaluated in {Seconds:F1} s with {Threads} threads.",
            Path.GetFileNameWithoutExtension(modelPath),
            watch.Elapsed.TotalSeconds,
            options.Threads);
        return _session;
    }

    /// <summary>
    /// The prompt files: the embedded ones (tuned to Qwen3-4B, Q4_K_M), or the same four files from a
    /// directory, for trying a prompt or another model without rebuilding.
    /// </summary>
    /// <param name="AssistantPrefix">
    /// What the answer of the model starts with, in front of the JSON. Qwen3 opens every answer with a thinking
    /// block; an empty one keeps it on familiar ground while the grammar forces JSON. Whitespace matters here, so
    /// this one is not trimmed.
    /// </param>
    /// <param name="Chat">
    /// Optional chat format with {{system}} and {{user}}, for a model whose template llama.cpp does not recognize
    /// (chat.txt in the directory); null uses the template of the model. Without the BOS token, which is added.
    /// </param>
    private sealed record PromptSet(string System, string User, string AssistantPrefix, string Gbnf, string? Chat)
    {
        public static PromptSet Load(string? directory) => new(
            Read(directory, "classify.system.txt").Trim(),
            Read(directory, "classify.user.txt").Trim(),
            Read(directory, "classify.assistant.txt"),
            Read(directory, "findings.gbnf").Trim(),
            directory is not null && File.Exists(Path.Combine(directory, "chat.txt"))
                ? Read(directory, "chat.txt")
                : null);

        public string Apply(LLamaWeights weights)
        {
            if (Chat is not null)
            {
                return Chat.Replace("{{system}}", System).Replace("{{user}}", User) + AssistantPrefix;
            }

            var template = new LLamaTemplate(weights) { AddAssistant = true };
            template.Add("system", System);
            template.Add("user", User);
            return Encoding.UTF8.GetString(template.Apply()) + AssistantPrefix;
        }

        private static string Read(string? directory, string name)
        {
            if (directory is not null)
            {
                return File.ReadAllText(Path.Combine(directory, name), Encoding.UTF8).ReplaceLineEndings("\n");
            }

            using var stream = typeof(LlmClassifier).Assembly.GetManifestResourceStream($"Caveat.Eval.Prompts.{name}")
                ?? throw new InvalidOperationException($"Embedded resource '{name}' is missing.");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd().ReplaceLineEndings("\n");
        }
    }

    /// <summary>The loaded model with the instructions already evaluated in its context.</summary>
    private sealed class Session : IDisposable
    {
        private readonly LLamaWeights _weights;
        private readonly LLamaContext _context;
        private readonly LLamaBatch _batch = new();
        private readonly int _batchSize;

        /// <summary>The prompt up to the post: identical for every post, evaluated once.</summary>
        private readonly LLamaToken[] _prefix;

        /// <summary>The rest of the prompt, starting with the placeholder of the post.</summary>
        private readonly string _suffixTemplate;

        /// <summary>Position after the last token in the model's memory.</summary>
        private int _end;

        private readonly string _gbnf;

        private Session(LLamaWeights weights, LLamaContext context, int batchSize, LLamaToken[] prefix, string suffixTemplate, string gbnf)
        {
            _weights = weights;
            _context = context;
            _batchSize = batchSize;
            _prefix = prefix;
            _suffixTemplate = suffixTemplate;
            _gbnf = gbnf;
        }

        public static async Task<Session> CreateAsync(
            LLamaWeights weights,
            ModelParams parameters,
            PromptSet prompts,
            ILogger? logger,
            CancellationToken cancellationToken)
        {
            // The chat template of the model, with the post still as a placeholder: everything in front of the
            // placeholder is identical for every post.
            var prompt = prompts.Apply(weights);

            var split = prompt.IndexOf(TextPlaceholder, StringComparison.Ordinal);
            if (split < 0)
            {
                throw new InvalidOperationException("The chat template dropped the post placeholder.");
            }

            var context = weights.CreateContext(parameters, logger);
            try
            {
                var prefix = context.Tokenize(prompt[..split], addBos: true, special: true);
                var session = new Session(weights, context, (int)parameters.BatchSize, prefix, prompt[split..], prompts.Gbnf);
                await session.DecodeAsync(prefix, startPosition: 0, cancellationToken).ConfigureAwait(false);
                session._end = prefix.Length;
                return session;
            }
            catch
            {
                context.Dispose();
                throw;
            }
        }

        public async Task<(string Answer, LlmTimings Timings)> InferAsync(
            string text,
            int maxTokens,
            bool reuseInstructions,
            CancellationToken cancellationToken)
        {
            var suffix = _context.Tokenize(_suffixTemplate.Replace(TextPlaceholder, text), addBos: false, special: true);
            if (_prefix.Length + suffix.Length + maxTokens > _context.ContextSize)
            {
                throw new InvalidOperationException(
                    $"The post is too long for the model: {suffix.Length} tokens, context {_context.ContextSize}.");
            }

            var promptWatch = Stopwatch.StartNew();
            int promptTokens;
            if (reuseInstructions)
            {
                // Back to the state right after the instructions: nothing leaks from one post to the next.
                if (_end > _prefix.Length)
                {
                    _context.NativeHandle.MemorySequenceRemove(LLamaSeqId.Zero, _prefix.Length, _end);
                }

                await DecodeAsync(suffix, _prefix.Length, cancellationToken).ConfigureAwait(false);
                promptTokens = suffix.Length;
            }
            else
            {
                _context.NativeHandle.MemoryClear(true);
                LLamaToken[] all = [.. _prefix, .. suffix];
                await DecodeAsync(all, 0, cancellationToken).ConfigureAwait(false);
                promptTokens = all.Length;
            }

            promptWatch.Stop();
            _end = _prefix.Length + suffix.Length;

            using var sampling = new DefaultSamplingPipeline
            {
                Temperature = 0f,
                Grammar = new Grammar(_gbnf, "root"),
            };
            var decoder = new StreamingTokenDecoder(_context);
            var answerTokens = 0;

            var answerWatch = Stopwatch.StartNew();
            while (answerTokens < maxTokens)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var token = sampling.Sample(_context.NativeHandle, _batch.TokenCount - 1);
                if (token.IsEndOfGeneration(_weights.Vocab))
                {
                    break;
                }

                decoder.Add(token);
                answerTokens++;

                _batch.Clear();
                _batch.Add(token, _end, LLamaSeqId.Zero, true);
                await DecodeBatchAsync(cancellationToken).ConfigureAwait(false);
                _end++;
            }

            answerWatch.Stop();

            var characters = new List<char>();
            decoder.Read(characters);
            return (
                new string([.. characters]),
                new LlmTimings(0, promptTokens, promptWatch.Elapsed.TotalSeconds, answerTokens, answerWatch.Elapsed.TotalSeconds, 0));
        }

        public void Dispose()
        {
            _context.Dispose();
            _weights.Dispose();
        }

        /// <summary>Evaluates tokens in batches; logits are requested only for the very last one.</summary>
        private async Task DecodeAsync(LLamaToken[] tokens, int startPosition, CancellationToken cancellationToken)
        {
            for (var offset = 0; offset < tokens.Length; offset += _batchSize)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var count = Math.Min(_batchSize, tokens.Length - offset);
                _batch.Clear();
                for (var i = 0; i < count; i++)
                {
                    var index = offset + i;
                    _batch.Add(tokens[index], startPosition + index, LLamaSeqId.Zero, index == tokens.Length - 1);
                }

                await DecodeBatchAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task DecodeBatchAsync(CancellationToken cancellationToken)
        {
            var result = await _context.DecodeAsync(_batch, cancellationToken).ConfigureAwait(false);
            if (result != DecodeResult.Ok)
            {
                throw new InvalidOperationException($"The model could not evaluate the input: {result}.");
            }
        }
    }
}
