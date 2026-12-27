namespace Caveat.Core.Tests;

public class SentenceSplitterTests
{
    private static string[] Split(string text, string language) =>
        [.. SentenceSplitter.Split(text, language).Select(s => text.Substring(s.Start, s.Length))];

    [Fact]
    public void SplitsOnFullStopQuestionAndExclamation()
    {
        Assert.Equal(
            ["Pak odešel!", "A co dál?", "Konec."],
            Split("Pak odešel! A co dál? Konec.", "cs"));
    }

    [Fact]
    public void CzechAbbreviationsDoNotEndASentence()
    {
        Assert.Equal(
            ["Přišel p. Novák, např. v pět.", "Pak odešel."],
            Split("Přišel p. Novák, např. v pět. Pak odešel.", "cs"));
    }

    [Fact]
    public void CzechOrdinalsAndDatesStayTogether()
    {
        Assert.Equal(
            ["Dne 14. 11. 2026 to skončilo.", "Ať žije 1. máj!"],
            Split("Dne 14. 11. 2026 to skončilo. Ať žije 1. máj!", "cs"));
    }

    [Fact]
    public void NumberAtTheEndOfASentenceEndsIt()
    {
        Assert.Equal(
            ["Stalo se to v roce 1989.", "Pak přišla změna."],
            Split("Stalo se to v roce 1989. Pak přišla změna.", "cs"));
    }

    [Fact]
    public void EllipsisAndRepeatedMarksEndASentence()
    {
        Assert.Equal(
            ["To už je moc…", "Proč?!", "Tři tečky...", "Kdo ví."],
            Split("To už je moc… Proč?! Tři tečky... Kdo ví.", "cs"));
    }

    [Fact]
    public void InitialsStayInsideTheSentence()
    {
        Assert.Equal(
            ["Mluvil J. Novák.", "Nikdo neodpověděl."],
            Split("Mluvil J. Novák. Nikdo neodpověděl.", "cs"));
    }

    [Fact]
    public void EnglishAbbreviationsDoNotEndASentence()
    {
        Assert.Equal(
            ["Mr. Smith met Dr. Jones.", "They agreed."],
            Split("Mr. Smith met Dr. Jones. They agreed.", "en"));
    }

    [Fact]
    public void ClosingQuoteBelongsToTheSentence()
    {
        Assert.Equal(
            ["He said \"never.\"", "Then he left."],
            Split("He said \"never.\" Then he left.", "en"));
    }

    [Fact]
    public void LineBreakAlwaysEndsASentence()
    {
        Assert.Equal(
            ["první blok bez tečky", "Druhý blok."],
            Split("první blok bez tečky\nDruhý blok.", "cs"));
    }

    [Fact]
    public void SpansPointIntoTheOriginalText()
    {
        const string text = "  První věta.   Druhá věta!  ";
        var spans = SentenceSplitter.Split(text, "cs");

        Assert.Equal(2, spans.Count);
        Assert.Equal("První věta.", text.Substring(spans[0].Start, spans[0].Length));
        Assert.Equal("Druhá věta!", text.Substring(spans[1].Start, spans[1].Length));
    }

    [Fact]
    public void EmptyTextHasNoSentences()
    {
        Assert.Empty(SentenceSplitter.Split("  \n ", "cs"));
    }
}
