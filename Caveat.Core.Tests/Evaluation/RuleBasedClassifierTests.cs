namespace Caveat.Core.Tests;

public class RuleBasedClassifierTests
{
    private static async Task<List<(string TypeId, string Passage)>> ClassifyAsync(string text)
    {
        var post = PostComposer.FromText(text);
        var findings = await new RuleBasedClassifier().ClassifyAsync(post, TestContext.Current.CancellationToken);
        return [.. findings.Select(f => (f.TypeId, post.Blocks[f.BlockIndex].Text.Substring(f.Start, f.Length)))];
    }

    [Fact]
    public void Descriptor_HasLocalizedNameAndExplanationForEveryType()
    {
        var descriptor = new RuleBasedClassifier().Descriptor;

        Assert.Equal(
            [RuleBasedClassifier.FalseDilemma, RuleBasedClassifier.Labeling, RuleBasedClassifier.AppealToFear],
            descriptor.FindingTypes.Select(t => t.Id));
        Assert.All(descriptor.FindingTypes, t =>
        {
            Assert.StartsWith(descriptor.Id + ".", t.Id);
            Assert.All(
                new[] { t.Name.En, t.Name.Cs, t.Explanation.En, t.Explanation.Cs },
                s => Assert.False(string.IsNullOrWhiteSpace(s)));
        });
    }

    [Fact]
    public async Task English_FindsDilemmaLabelAndFear()
    {
        var findings = await ClassifyAsync(
            "Either we act now or everything is lost. Those traitors will destroy our country.");

        Assert.Contains((RuleBasedClassifier.FalseDilemma, "Either we act now or everything is lost"), findings);
        Assert.Contains((RuleBasedClassifier.Labeling, "traitors"), findings);
        Assert.Contains((RuleBasedClassifier.AppealToFear, "will destroy our country"), findings);
    }

    [Fact]
    public async Task Czech_FindsDilemmaLabelAndFear()
    {
        var findings = await ClassifyAsync(
            "Buď zakročíme hned, nebo je všechno ztraceno. Ti zrádci nám zničí zemi, než bude pozdě.");

        Assert.Contains((RuleBasedClassifier.FalseDilemma, "Buď zakročíme hned, nebo je všechno ztraceno"), findings);
        Assert.Contains((RuleBasedClassifier.Labeling, "zrádci"), findings);
        Assert.Contains((RuleBasedClassifier.AppealToFear, "zničí zemi, než bude pozdě"), findings);
    }

    [Theory]
    [InlineData("I had a nice walk in the park today and the weather was lovely.")]
    [InlineData("Dnes jsem byl na příjemné procházce v parku a počasí bylo krásné.")]
    public async Task NeutralText_HasNoFindings(string text)
    {
        Assert.Empty(await ClassifyAsync(text));
    }

    [Fact]
    public async Task OnlyBodyBlocks_AreClassified()
    {
        var post = new ExtractedPost("en", [new PostBlock(BlockKind.Other, "Those traitors!", [])]);

        Assert.Empty(await new RuleBasedClassifier().ClassifyAsync(post, TestContext.Current.CancellationToken));
    }
}
