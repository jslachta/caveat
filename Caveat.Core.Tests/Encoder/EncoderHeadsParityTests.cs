using System.Text.Json;

namespace Caveat.Core.Tests;

/// <summary>
/// The classifier in .NET must give the same scores as the training pipeline, otherwise the thresholds chosen there
/// mean nothing here. The reference scores in training/data/parity/ were computed in Python with the bundled model.
/// </summary>
public class EncoderHeadsParityTests
{
    private static readonly string ModelDirectory = Repository.File("Caveat.App", "Resources", "Raw", "encoder");

    [Fact]
    public async Task ScoresMatchTheTrainingPipeline()
    {
        using var classifier = OpenBundled();
        using var reference = JsonDocument.Parse(
            File.ReadAllText(Repository.File("training", "data", "parity", "encoder_scores.json")));
        var samples = reference.RootElement.GetProperty("samples").EnumerateArray().ToList();
        Assert.NotEmpty(samples);

        var worst = 0f;
        foreach (var sample in samples)
        {
            var scores = await classifier.ScoreSentenceAsync(sample.GetProperty("text").GetString()!, TestContext.Current.CancellationToken);
            foreach (var expected in sample.GetProperty("scores").EnumerateObject())
            {
                worst = Math.Max(worst, Math.Abs(scores[expected.Name] - expected.Value.GetSingle()));
            }
        }

        Assert.True(worst < 0.01f, $"Largest difference in score: {worst}");
    }

    [Fact]
    public async Task FindingIsTheWholeSentenceInsideItsBlock()
    {
        using var classifier = OpenBundled();
        var post = PostComposer.FromText("Dnes je hezky. Sdílejte hned, než to smažou! Zítra má pršet.");
        var findings = await classifier.ClassifyAsync(post, TestContext.Current.CancellationToken);

        Assert.All(findings, f =>
        {
            Assert.StartsWith("encoder.", f.TypeId);
            var passage = post.Blocks[f.BlockIndex].Text.Substring(f.Start, f.Length);
            Assert.Contains(passage, new[] { "Dnes je hezky.", "Sdílejte hned, než to smažou!", "Zítra má pršet." });
        });
        Assert.Equal(3, classifier.LastTimings?.Sentences);
    }

    [Fact]
    public async Task SentenceJustBelowTheThreshold_IsANearMissAndNotAFinding()
    {
        using var classifier = OpenBundled();
        var post = PostComposer.FromText("Rada se sejde v úterý. Starosta je jen loutka developerů.");

        Assert.Empty(await classifier.ClassifyAsync(post, TestContext.Current.CancellationToken));
        var miss = Assert.Single(await classifier.NearMissesAsync(post, TestContext.Current.CancellationToken));

        Assert.Equal("encoder.name_calling", miss.Finding.TypeId);
        Assert.Equal("Starosta je jen loutka developerů.", post.Blocks[0].Text.Substring(miss.Finding.Start, miss.Finding.Length));
        Assert.InRange(miss.Distance, 0.0001f, EncoderHeadsOptions.Default.NearMissMargin);
    }

    private static EncoderHeadsClassifier OpenBundled()
    {
        var headsPath = Path.Combine(ModelDirectory, "heads.json");
        Assert.SkipUnless(File.Exists(headsPath), "The bundled model is missing.");
        var files = new EncoderHeadsFiles(
            Path.Combine(ModelDirectory, "encoder.int8.onnx"), Path.Combine(ModelDirectory, "sentencepiece.bpe.model"));
        var text = new LocalizedText("name", "název");
        return new EncoderHeadsClassifier(
            _ => Task.FromResult(files), path => new XlmRobertaTokenizer(path), HeadsFile.Parse(File.ReadAllText(headsPath)),
            _ => (text, text), EncoderHeadsOptions.Default);
    }
}
