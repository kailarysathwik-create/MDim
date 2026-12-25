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
            new LyricLine(2.0, "చందమామ గులాబీ", Words: [
                new LyricWord(2.0, "చందమామ "),
                new LyricWord(2.6, "గులాబీ")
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
        Assert.Equal(["moon", "rose"], annotated.Lines[1].ObjectCues!.Select(c => c.Category));
        Assert.Equal(["heart", "rain", "moon"], annotated.Lines[2].ObjectCues!.Select(c => c.Category));
        Assert.Null(annotated.Lines[3].ObjectCues);
    }

    [Fact]
    public void PhraseWinsOverSingleWordsAndExclusionsSkipIdioms()
    {
        var matcher = LyricObjectMatcher.LoadEmbeddedDefault();

        var broken = matcher.MatchLine(new LyricLine(0, "My broken heart aches"));
        Assert.Single(broken);
        Assert.Equal("broken-heart", broken[0].Category);

        var flaming = matcher.MatchLine(new LyricLine(0, "Set my heart on fire tonight"));
        Assert.Single(flaming);
        Assert.Equal("flaming-heart", flaming[0].Category);

        var idiom = matcher.MatchLine(new LyricLine(0, "I fall in love too fast"));
        Assert.Empty(idiom);

        var negated = matcher.MatchLine(new LyricLine(0, "There is no rain outside"));
        Assert.Empty(negated);

        var negatedHindi = matcher.MatchLine(new LyricLine(0, "aaj nahi baarish"));
        Assert.Empty(negatedHindi);
    }

    [Fact]
    public void TrimsPunctuationWhilePreservingIndicCombiningMarks()
    {
        Assert.Equal("rain", LyricObjectMatcher.NormalizeToken("\"Rain!\","));
        Assert.Equal("ప్రేమ", LyricObjectMatcher.NormalizeToken("ప్రేమ,"));
        Assert.Equal("चाँद", LyricObjectMatcher.NormalizeToken("चाँद!"));
    }
}
