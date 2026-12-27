using Caveat.Eval;

namespace Caveat.Core.Tests;

public class QuoteLocatorTests
{
    private static string? Located(string text, string quote) =>
        QuoteLocator.Find(text, quote) is { } p ? text.Substring(p.Start, p.Length) : null;

    [Fact]
    public void ExactQuote_IsFoundAtItsPosition()
    {
        const string text = "Ti zrádci nám zničí zemi.";

        Assert.Equal((3, 6), QuoteLocator.Find(text, "zrádci"));
    }

    [Fact]
    public void QuoteNotInText_IsNotFound()
    {
        Assert.Null(QuoteLocator.Find("Ti zrádci nám zničí zemi.", "zrádcové"));
    }

    [Theory]
    [InlineData("Those Traitors again.", "traitors")]
    [InlineData("Ti zrádci nám zničí zemi.", "zradci")]
    public void CaseAndDiacritics_MustMatch(string text, string quote)
    {
        Assert.Null(QuoteLocator.Find(text, quote));
    }

    [Fact]
    public void LineBreakInText_MatchesSpaceInQuote()
    {
        const string text = "Buď zakročíme hned,\nnebo je všechno ztraceno. Konec.";

        Assert.Equal(
            "Buď zakročíme hned,\nnebo je všechno ztraceno",
            Located(text, "Buď zakročíme hned, nebo je všechno ztraceno"));
    }

    [Fact]
    public void RepeatedWhitespace_IsTolerated()
    {
        Assert.Equal("we  act   now", Located("Either we  act   now or never.", "we act now"));
    }

    [Theory]
    [InlineData("It’s “now or never”, they say.", "It's \"now or never\"")]
    [InlineData("Říká: „teď, nebo nikdy“ – a hotovo.", "\"teď, nebo nikdy\" - a hotovo")]
    public void TypographicQuotesAndDashes_AreTolerated(string text, string quote)
    {
        Assert.NotNull(QuoteLocator.Find(text, quote));
    }

    [Fact]
    public void QuoteWithSurroundingWhitespace_IsTrimmed()
    {
        Assert.Equal("traitors", Located("Those traitors again.", "  traitors \n"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("or")]
    public void TooShortQuote_IsNotFound(string quote)
    {
        Assert.Null(QuoteLocator.Find("Either now or never.", quote));
    }

    [Fact]
    public void RepeatedPassage_ReturnsFirstOccurrence()
    {
        Assert.Equal((0, 8), QuoteLocator.Find("traitors and more traitors", "traitors"));
    }
}
