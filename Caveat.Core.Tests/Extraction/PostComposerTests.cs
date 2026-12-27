namespace Caveat.Core.Tests;

public class PostComposerTests
{
    private static PostBlock Block(string text, float confidence = 0.95f)
    {
        var words = new List<OcrWord>();
        var position = 0;
        foreach (var word in text.Split(' '))
        {
            words.Add(new OcrWord(word, position, word.Length, confidence, default));
            position += word.Length + 1;
        }

        return new PostBlock(BlockKind.Other, text, words);
    }

    private static ExtractedPost Candidates(string language, params PostBlock[] blocks) => new(language, blocks);

    [Fact]
    public void FromText_MakesSingleBodyBlockWithoutOcrWords()
    {
        var post = PostComposer.FromText("  Either we act now\r\nor everything is lost.\n\n");

        var block = Assert.Single(post.Blocks);
        Assert.Equal(BlockKind.Body, block.Kind);
        Assert.Equal("Either we act now\nor everything is lost.", block.Text);
        Assert.Empty(block.Words);
    }

    [Theory]
    [InlineData("Buď zakročíme hned, nebo je všechno ztraceno.", "cs")]
    [InlineData("Either we act now or everything is lost.", "en")]
    public void FromText_DetectsLanguage(string text, string expected)
    {
        Assert.Equal(expected, PostComposer.FromText(text).Language);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n ")]
    public void FromText_RejectsEmptyText(string text)
    {
        Assert.Throws<ArgumentException>(() => PostComposer.FromText(text));
    }

    [Fact]
    public void FromSelection_SingleBlock_KeepsTextAndWords()
    {
        var candidates = Candidates("en", Block("Status bar"), Block("Either we act now"));

        var block = Assert.Single(PostComposer.FromSelection(candidates, [1]).Blocks);

        Assert.Equal(BlockKind.Body, block.Kind);
        Assert.Equal("Either we act now", block.Text);
        Assert.Equal(candidates.Blocks[1].Words, block.Words);
    }

    [Fact]
    public void FromSelection_MoreBlocks_JoinsWithNewlineInReadingOrder()
    {
        var candidates = Candidates("en", Block("First paragraph."), Block("Card text"), Block("Second paragraph."));

        var block = Assert.Single(PostComposer.FromSelection(candidates, [2, 0, 2]).Blocks);

        Assert.Equal("First paragraph.\nSecond paragraph.", block.Text);
    }

    [Fact]
    public void FromSelection_RecalculatesWordPositionsAndKeepsConfidence()
    {
        var candidates = Candidates("en", Block("First paragraph."), Block("Secnod paragraph.", confidence: 0.5f));

        var block = Assert.Single(PostComposer.FromSelection(candidates, [0, 1]).Blocks);

        Assert.All(block.Words, w => Assert.Equal(w.Text, block.Text.Substring(w.Start, w.Length)));
        Assert.Equal([0.95f, 0.95f, 0.5f, 0.5f], block.Words.Select(w => w.Confidence));
    }

    [Fact]
    public void FromSelection_CzechLettersInSelection_WinOverCandidateLanguage()
    {
        var candidates = Candidates("en", Block("Buď zakročíme hned, nebo je všechno ztraceno."));

        Assert.Equal("cs", PostComposer.FromSelection(candidates, [0]).Language);
    }

    [Fact]
    public void FromSelection_WithoutCzechLetters_KeepsCandidateLanguage()
    {
        var candidates = Candidates("cs", Block("Bud zakrocime hned"));

        Assert.Equal("cs", PostComposer.FromSelection(candidates, [0]).Language);
    }

    [Fact]
    public void FromSelection_RejectsEmptySelection()
    {
        Assert.Throws<ArgumentException>(() => PostComposer.FromSelection(Candidates("en", Block("Text")), []));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void FromSelection_RejectsIndexOutOfRange(int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PostComposer.FromSelection(Candidates("en", Block("Text")), [index]));
    }
}
