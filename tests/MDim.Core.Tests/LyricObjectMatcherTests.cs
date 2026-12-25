using MDim.Core.Lyrics;
using MDim.Core.Objects;
using Xunit;

namespace MDim.Core.Tests;

public sealed class LyricObjectMatcherTests
{
    [Fact]
    public void MatchesEnglishTeluguHindiAndRomanizedKeywords()
    {
        var matcher = LyricObjectMatcher.LoadEmbeddedDefault();
        var doc = new LyricDocument([
            new LyricLine(0.0, "Soft rain and prema vaana", Words: [
                new LyricWord(0.0, "Soft "),
                new LyricWord(0.3, "rain "),
                new LyricWord(0.6, "and "),
                new LyricWord(0.9, "prema "),
                new LyricWord(1.2, "vaana")
            ]),
            new LyricLine(2.0, "చందమామ రాత్రి", Words: [
                new LyricWord(2.0, "చందమామ "),
                new LyricWord(2.6, "రాత్రి")
            ]),
            new LyricLine(4.0, "pyaar बारिश चाँद", Words: [
                new LyricWord(4.0, "pyaar "),
                new LyricWord(4.5, "बारिश "),
                new LyricWord(5.0, "चाँद")
            ]),
            new LyricLine(6.0, "just ordinary walking words", Words: [
                new LyricWord(6.0, "just "),
                new LyricWord(6.3, "ordinary")
            ])
        ], LyricsKind.Words);

        var annotated = matcher.Annotate(doc);

        Assert.Equal(["rain", "heart"], annotated.Lines[0].ObjectCues!.Select(c => c.Category));
        Assert.Equal(["moon", "night"], annotated.Lines[1].ObjectCues!.Select(c => c.Category));
        Assert.Equal(["heart", "rain", "moon"], annotated.Lines[2].ObjectCues!.Select(c => c.Category));
        Assert.Null(annotated.Lines[3].ObjectCues);
    }

    [Fact]
    public void TrimsPunctuationWhilePreservingIndicCombiningMarks()
    {
        Assert.Equal("rain", LyricObjectMatcher.NormalizeToken("\"Rain!\","));
        Assert.Equal("ప్రేమ", LyricObjectMatcher.NormalizeToken("ప్రేమ,"));
        Assert.Equal("चाँद", LyricObjectMatcher.NormalizeToken("चाँद!"));
    }
}
