namespace Caveat.Core.Tests;

public class PostEvaluatorTests
{
    private const string Text = "Either we act now or everything is lost.";

    private static readonly FindingType TypeA = new("a.one", new("One", "Jedna"), new("First.", "První."));
    private static readonly FindingType TypeB = new("b.two", new("Two", "Dvě"), new("Second.", "Druhá."));

    private sealed class StubClassifier(string id, FindingType type, string[] languages, params Finding[] findings) : IClassifier
    {
        public int Calls { get; private set; }

        public NearMiss[] NearMisses { get; init; } = [];

        public Task<IReadOnlyList<NearMiss>> NearMissesAsync(ExtractedPost post, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<NearMiss>>(NearMisses);

        public ClassifierDescriptor Descriptor { get; } = new(id, "1", languages, [type]);

        public Task<IReadOnlyList<Finding>> ClassifyAsync(ExtractedPost post, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<Finding>>(findings);
        }
    }

    private static StubClassifier A(params Finding[] findings) => new("a", TypeA, ["en", "cs"], findings);

    private static StubClassifier B(params Finding[] findings) => new("b", TypeB, ["en"], findings);

    /// <summary>A post whose words all have the given confidence, except the ones listed as uncertain.</summary>
    private static ExtractedPost Post(string language = "en", params string[] uncertainWords)
    {
        var words = new List<OcrWord>();
        var position = 0;
        foreach (var word in Text.Split(' '))
        {
            words.Add(new OcrWord(word, position, word.Length, uncertainWords.Contains(word) ? 0.3f : 0.95f, default));
            position += word.Length + 1;
        }

        return new ExtractedPost(language, [new PostBlock(BlockKind.Body, Text, words)]);
    }

    private static Task<IReadOnlyList<EvaluatedFinding>> EvaluateAsync(ExtractedPost post, params IClassifier[] classifiers) =>
        new PostEvaluator(classifiers, ExtractionThresholds.Default)
            .EvaluateAsync(post, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Finding_GetsItsTypeFromTheDescriptor()
    {
        var finding = new Finding("a.one", 0, 0, 6, 0.9f);

        var evaluated = Assert.Single(await EvaluateAsync(Post(), A(finding)));

        Assert.Equal(finding, evaluated.Finding);
        Assert.Equal(TypeA, evaluated.Type);
    }

    [Fact]
    public async Task FindingsOfMoreClassifiers_AreMergedAndOrderedByPosition()
    {
        var late = new Finding("a.one", 0, 21, 18, 1f);
        var early = new Finding("b.two", 0, 0, 6, 1f);

        var evaluated = await EvaluateAsync(Post(), A(late), B(early));

        Assert.Equal([early, late], evaluated.Select(e => e.Finding));
    }

    [Fact]
    public async Task ClassifierNotSupportingPostLanguage_IsNotRun()
    {
        var englishOnly = B(new Finding("b.two", 0, 0, 6, 1f));

        var evaluated = await EvaluateAsync(Post(language: "cs"), englishOnly);

        Assert.Empty(evaluated);
        Assert.Equal(0, englishOnly.Calls);
    }

    [Fact]
    public async Task FindingTouchingUncertainWord_IsDropped()
    {
        // "everything" (21..31) was read with low confidence.
        var post = Post("en", "everything");
        var touching = new Finding("a.one", 0, 18, 13, 1f);
        var clear = new Finding("a.one", 0, 0, 17, 1f);

        var evaluated = await EvaluateAsync(post, A(touching, clear));

        Assert.Equal([clear], evaluated.Select(e => e.Finding));
    }

    [Fact]
    public async Task PastedText_HasNoOcrWordsAndKeepsAllFindings()
    {
        var post = PostComposer.FromText(Text);

        Assert.Single(await EvaluateAsync(post, A(new Finding("a.one", 0, 0, 6, 1f))));
    }

    [Theory]
    [InlineData("a.unknown", 0, 0, 6)]
    [InlineData("a.one", 1, 0, 6)]
    [InlineData("a.one", -1, 0, 6)]
    [InlineData("a.one", 0, -1, 6)]
    [InlineData("a.one", 0, 0, 0)]
    [InlineData("a.one", 0, 35, 10)]
    public async Task InvalidFinding_IsDropped(string typeId, int block, int start, int length)
    {
        Assert.Empty(await EvaluateAsync(Post(), A(new Finding(typeId, block, start, length, 1f))));
    }

    [Fact]
    public async Task SameTypeAndPassageTwice_IsShownOnce()
    {
        var evaluated = await EvaluateAsync(
            Post(),
            A(new Finding("a.one", 0, 0, 6, 1f), new Finding("a.one", 0, 0, 6, 0.5f)));

        Assert.Single(evaluated);
    }

    [Fact]
    public async Task NearMisses_AreSeparateFromFindings_NearestFirst_WithoutUncertainWords()
    {
        var far = new NearMiss(new Finding("a.one", 0, 0, 6, 0.81f), 0.09f);
        var near = new NearMiss(new Finding("a.one", 0, 7, 10, 0.89f), 0.01f);
        var misread = new NearMiss(new Finding("a.one", 0, 18, 13, 0.89f), 0.01f); // touches "everything"
        var classifier = new StubClassifier("a", TypeA, ["en"]) { NearMisses = [far, misread, near] };
        var evaluator = new PostEvaluator([classifier], ExtractionThresholds.Default);
        var post = Post("en", "everything");

        Assert.Empty(await evaluator.EvaluateAsync(post, TestContext.Current.CancellationToken));
        var misses = await evaluator.NearMissesAsync(post, TestContext.Current.CancellationToken);

        Assert.Equal([near.Finding, far.Finding], misses.Select(m => m.Finding));
    }

    [Fact]
    public void Descriptors_ListAllClassifiers()
    {
        var evaluator = new PostEvaluator([A(), B()], ExtractionThresholds.Default);

        Assert.Equal(["a", "b"], evaluator.Descriptors.Select(d => d.Id));
    }
}
