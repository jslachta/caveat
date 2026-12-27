using Caveat.Eval;

namespace Caveat.Core.Tests;

public class LlmResponseParserTests
{
    private const string Text = "Buď zakročíme hned, nebo je všechno ztraceno. Ti zrádci nám zničí zemi.";

    private static IReadOnlyList<Finding> Parse(string json) => LlmResponseParser.Parse(json, "llm", 2, Text);

    [Fact]
    public void Findings_GetPrefixedTypeBlockIndexAndPosition()
    {
        var findings = Parse("""{"findings":[{"type":"labeling","quote":"zrádci"},{"type":"appeal-to-fear","quote":"zničí zemi"}]}""");

        Assert.Equal(
            [new Finding("llm.labeling", 2, 49, 6, 1f), new Finding("llm.appeal-to-fear", 2, 60, 10, 1f)],
            findings);
    }

    [Fact]
    public void EmptyList_YieldsNoFindings()
    {
        Assert.Empty(Parse("""{"findings":[]}"""));
    }

    [Fact]
    public void QuoteThatIsNotInTheText_IsDropped()
    {
        var findings = Parse("""{"findings":[{"type":"labeling","quote":"vlastizrádci"},{"type":"labeling","quote":"zrádci"}]}""");

        Assert.Equal("zrádci", Text.Substring(Assert.Single(findings).Start, 6));
    }

    [Fact]
    public void EscapedCharactersInQuote_AreDecoded()
    {
        var findings = LlmResponseParser.Parse(
            """{"findings":[{"type":"labeling","quote":"\"zrádci\""}]}""", "llm", 0, "Jsou to \"zrádci\".");

        Assert.Equal(new Finding("llm.labeling", 0, 8, 8, 1f), Assert.Single(findings));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"findings":[{"type":"labeling","quote":"zrádci"},{"type":"lab""")]
    [InlineData("""{"result":[]}""")]
    [InlineData("""{"findings":"none"}""")]
    [InlineData("""[]""")]
    public void BrokenOrUnexpectedAnswer_YieldsNoFindings(string json)
    {
        Assert.Empty(Parse(json));
    }

    [Theory]
    [InlineData("""{"findings":[{"quote":"zrádci"}]}""")]
    [InlineData("""{"findings":[{"type":"labeling"}]}""")]
    [InlineData("""{"findings":[{"type":1,"quote":"zrádci"}]}""")]
    [InlineData("""{"findings":["zrádci"]}""")]
    public void IncompleteItem_IsSkipped(string json)
    {
        Assert.Empty(Parse(json));
    }
}
