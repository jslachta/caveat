namespace Caveat.Core.Tests;

public class HeuristicPostExtractorTests
{
    private static async Task<ExtractionResult> ExtractAsync(OcrPage? page, ExtractionThresholds? thresholds = null)
    {
        var extractor = new HeuristicPostExtractor(new FakeOcrEngine(page), thresholds ?? ExtractionThresholds.Default);
        return await extractor.ExtractAsync(Stream.Null, TestContext.Current.CancellationToken);
    }

    private static ExtractedPost Post(ExtractionResult result) =>
        Assert.IsType<ExtractionResult.Success>(result).Post;

    private static ExtractionFailureReason Reason(ExtractionResult result) =>
        Assert.IsType<ExtractionResult.Failed>(result).Failure.Reason;

    /// <summary>Texts of the preselected blocks.</summary>
    private static IEnumerable<string> Suggested(ExtractedPost post) =>
        post.Blocks.Where(b => b.Kind == BlockKind.Body).Select(b => b.Text);

    private static PageBuilder DetailPost() => new PageBuilder()
        .Line("12:30 5G")
        .Gap()
        .Line("Jane Doe")
        .Line("@janedoe")
        .Line("Either we act now or")
        .Line("everything is lost forever.")
        .Line("10:15 AM · Nov 3, 2026 · 12K Views")
        .Line("123 Reposts 45 Quotes 678 Likes")
        .Line("Most relevant replies");

    [Fact]
    public async Task UndecodableImage_Fails()
    {
        Assert.Equal(ExtractionFailureReason.UnreadableImage, Reason(await ExtractAsync(null)));
    }

    [Fact]
    public async Task EmptyPage_FailsWithNoText()
    {
        Assert.Equal(ExtractionFailureReason.NoText, Reason(await ExtractAsync(new PageBuilder().Build())));
    }

    [Fact]
    public async Task DetailPost_IsCutIntoBlocksInReadingOrder()
    {
        var post = Post(await ExtractAsync(DetailPost().Build()));

        Assert.Equal(
            [
                "12:30 5G",
                "Jane Doe",
                "@janedoe",
                "Either we act now or everything is lost forever.",
                "10:15 AM · Nov 3, 2026 · 12K Views 123 Reposts 45 Quotes 678 Likes",
                "Most relevant replies",
            ],
            post.Blocks.Select(b => b.Text));
    }

    [Fact]
    public async Task OnlyKindsUsed_AreBodyForTheGuessAndOtherForTheRest()
    {
        var post = Post(await ExtractAsync(DetailPost().Build()));

        Assert.Equal(
            [BlockKind.Other, BlockKind.Other, BlockKind.Other, BlockKind.Body, BlockKind.Other, BlockKind.Other],
            post.Blocks.Select(b => b.Kind));
    }

    [Fact]
    public async Task WordPositions_PointIntoBlockText()
    {
        var post = Post(await ExtractAsync(DetailPost().Build()));

        foreach (var block in post.Blocks)
        {
            Assert.All(block.Words, w => Assert.Equal(w.Text, block.Text.Substring(w.Start, w.Length)));
        }
    }

    [Fact]
    public async Task PageWithoutHeader_SuggestsBlockWithMostWords()
    {
        var page = new PageBuilder()
            .Line("A short caption here")
            .Gap()
            .Line("Some longer text without any author")
            .Line("that continues on a second line")
            .Build();

        Assert.Equal(
            ["Some longer text without any author that continues on a second line"],
            Suggested(Post(await ExtractAsync(page))));
    }

    [Fact]
    public async Task HeaderOnOneLine_IsItsOwnBlockAndTextUnderItIsSuggested()
    {
        var page = new PageBuilder()
            .Line("Home is where the heart is")
            .Line("Jane Doe @janedoe · 2h")
            .Line("Either we act now or everything is lost.")
            .Build();

        var post = Post(await ExtractAsync(page));

        Assert.Equal(
            ["Home is where the heart is", "Jane Doe @janedoe · 2h", "Either we act now or everything is lost."],
            post.Blocks.Select(b => b.Text));
        Assert.Equal(["Either we act now or everything is lost."], Suggested(post));
    }

    [Fact]
    public async Task MentionInSentence_DoesNotCutTheBlock()
    {
        var page = new PageBuilder()
            .Line("Jane Doe")
            .Line("@janedoe")
            .Line("This says it all, thanks @bob for the tip.")
            .Line("They really are something else.")
            .Build();

        Assert.Equal(
            ["This says it all, thanks @bob for the tip. They really are something else."],
            Suggested(Post(await ExtractAsync(page))));
    }

    [Fact]
    public async Task ParagraphsOfOnePost_AreSeparateBlocksAndAllSuggested()
    {
        var page = new PageBuilder()
            .Line("Jane Doe")
            .Line("@janedoe")
            .Line("First paragraph of the post.")
            .Gap()
            .Line("Second paragraph of the post.")
            .Build();

        Assert.Equal(
            ["First paragraph of the post.", "Second paragraph of the post."],
            Suggested(Post(await ExtractAsync(page))));
    }

    [Fact]
    public async Task TextAfterLargeGap_IsOfferedButNotSuggested()
    {
        var page = new PageBuilder()
            .Line("Jane Doe")
            .Line("@janedoe")
            .Line("Either we act now or everything is lost.")
            .Gap().Gap()
            .Line("Text read from an attached image")
            .Build();

        var post = Post(await ExtractAsync(page));

        Assert.Equal(["Either we act now or everything is lost."], Suggested(post));
        Assert.Contains(post.Blocks, b => b.Text == "Text read from an attached image" && b.Kind == BlockKind.Other);
    }

    [Fact]
    public async Task NextPostHeaderWithMisreadHandle_EndsTheSuggestion()
    {
        var page = new PageBuilder()
            .Line("Jane Doe @janedoe · 2h")
            .Line("Either we act now or everything is lost.")
            .Line("HOW THING... © ~©Howthin.. -1m +")
            .Line("Imagine trying to explain this to someone.")
            .Build();

        var post = Post(await ExtractAsync(page));

        Assert.Equal(["Either we act now or everything is lost."], Suggested(post));
        Assert.Equal("Imagine trying to explain this to someone.", post.Blocks[^1].Text);
    }

    [Fact]
    public async Task BodyMentioningTimeOrLikes_IsNotCut()
    {
        var page = new PageBuilder()
            .Line("Jane Doe")
            .Line("@janedoe")
            .Line("Meet me at 10:15 if you like")
            .Line("what he likes to call a plan.")
            .Build();

        Assert.Equal(
            ["Meet me at 10:15 if you like what he likes to call a plan."],
            Suggested(Post(await ExtractAsync(page))));
    }

    /// <summary>
    /// OCR output of a real dark-mode timeline screenshot (first device test): icons read as junk,
    /// a link card under the text, the action row, and the next post below. Line spacing is estimated.
    /// </summary>
    [Fact]
    public async Task TimelineScreenshot_SuggestsOnlyTheTextOfTheFirstPost()
    {
        var page = new PageBuilder()
            .Line("21:48 ~4 © ~A ~ul ~M ~xcom/home + : ~ee X ( Předplatit")
            .Gap()
            .Line("| Pro vás Sleduji + ~12 Uživatel Timothy Snyder repostoval")
            .Line("~& Aaron Rupar © ~@atrupar: 4h ~(Joon")
            .Line("~=» ~\"I ~think of the Minneapolis/St. Paul area as")
            .Line("being of world historical importance, so I’ve")
            .Line("that courage is necessary.\"")
            .Gap().Gap()
            .Line("~Z ~= ~on")
            .Gap().Gap()
            .Line("In conversation with Tim Snyder ~= pa")
            .Gap()
            .Line("Od publicnotice.co")
            .Gap()
            .Line("~© 20 ~01152 ~O75 ~ii 43tis. ~LJ ~©")
            .Gap()
            .Line("~(©) HOW THING... © ~8 ~©Howthin.. -1m ~(Z +")
            .Line("Imagine trying to explain this to someone 100")
            .Line("years ago.. ®")
            .Build();

        var post = Post(await ExtractAsync(page));

        Assert.Equal(
            ["\"I think of the Minneapolis/St. Paul area as being of world historical importance, so I’ve that courage is necessary.\""],
            Suggested(post));
        Assert.Equal(
            [
                "21:48 4 © A ul M xcom/home + : ee X ( Předplatit",
                "| Pro vás Sleduji + 12 Uživatel Timothy Snyder repostoval",
                "Aaron Rupar © @atrupar: 4h (Joon",
            ],
            post.Blocks.Take(3).Select(b => b.Text));
        Assert.Equal(
            [
                "Z on",
                "In conversation with Tim Snyder pa",
                "Od publicnotice.co",
                "20 01152 O75 ii 43tis. LJ",
                "HOW THING... © 8 ©Howthin.. -1m (Z +",
                "Imagine trying to explain this to someone 100 years ago.. ®",
            ],
            post.Blocks.Skip(4).Select(b => b.Text));
    }

    [Fact]
    public async Task NoBlockWithEnoughWords_FailsWithNoText()
    {
        var page = new PageBuilder().Line("Jane Doe").Line("@janedoe").Line("Wow").Build();

        Assert.Equal(ExtractionFailureReason.NoText, Reason(await ExtractAsync(page)));
    }

    [Fact]
    public async Task NoReadableBlock_FailsWithLowConfidence()
    {
        var page = new PageBuilder()
            .Line("Jane Doe")
            .Line("@janedoe")
            .Line("Either we act now or everything is lost.", confidence: 0.4f)
            .Build();

        Assert.Equal(ExtractionFailureReason.LowConfidence, Reason(await ExtractAsync(page)));
    }

    [Fact]
    public async Task UnreadableBlockNextToReadableOne_DoesNotFail()
    {
        var page = new PageBuilder()
            .Line("this was read very badly", confidence: 0.2f)
            .Gap()
            .Line("Jane Doe")
            .Line("@janedoe")
            .Line("Either we act now or everything is lost.")
            .Build();

        Assert.Equal(["Either we act now or everything is lost."], Suggested(Post(await ExtractAsync(page))));
    }

    [Fact]
    public async Task WordConfidence_IsKeptPerWord()
    {
        var page = new PageBuilder()
            .Line("Jane Doe")
            .Line("@janedoe")
            .Line("Either we act now")
            .Line("or evervthing", confidence: 0.5f)
            .Line("is lost forever.")
            .Build();

        var body = Post(await ExtractAsync(page)).Blocks.Single(b => b.Kind == BlockKind.Body);

        Assert.Equal(
            ["or", "evervthing"],
            body.Words.Where(w => w.Confidence < ExtractionThresholds.Default.UncertainWordConfidence).Select(w => w.Text));
    }

    [Theory]
    [InlineData("Buď zakročíme hned, nebo je všechno ztraceno.", null, "cs")]
    [InlineData("Either we act now or everything is lost.", null, "en")]
    [InlineData("Bud zakrocime hned, nebo je vsechno ztraceno.", "ces", "cs")]
    [InlineData("Either we act now or everything is lost.", "eng", "en")]
    public async Task Language_IsDetectedFromSuggestedBlocks(string body, string? ocrLanguage, string expected)
    {
        var page = new PageBuilder()
            .Line("Jane Doe")
            .Line("@janedoe")
            .Line(body, language: ocrLanguage)
            .Build();

        Assert.Equal(expected, Post(await ExtractAsync(page)).Language);
    }
}
