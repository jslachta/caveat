namespace Caveat.Core;

internal static class LanguageDetector
{
    private const string CzechSpecificLetters = "ěščřžůťďňĚŠČŘŽŮŤĎŇ";

    /// <summary>
    /// Czech-specific letters are a strong signal on their own. Without them the caller's fallback decides
    /// (for OCR text the per-word language of the engine, otherwise English).
    /// </summary>
    public static string Detect(string text, string fallback) =>
        text.Count(c => CzechSpecificLetters.Contains(c)) >= 2 ? "cs" : fallback;
}
