using MDim.Core.Lyrics;
using Xunit;

namespace MDim.Core.Tests;

/// <summary>
/// Ported from backlit test/lrc.test.ts (MIT), plus enhanced LRC inline word-tag tests.
/// </summary>
public sealed class LrcParserTests
{
    [Fact]
    public void ParsesStampsSortsAndKeepsOneGapMarker()
    {
        var lines = LrcParser.Parse("[ar:x]\n[00:05.50]second\n[00:01.00]first\n[00:09.00]\n[00:10.00]\n[01:02.25]later\n");
        Assert.Equal(["first", "second", "", "later"], lines.Select(x => x.Text));
        Assert.Equal(62.25, lines[3].Time);
    }

    [Fact]
    public void RepeatedStampsAndEnhancedWordTags()
    {
        var repeated = LrcParser.Parse("[00:10.00][00:30.00]chorus <00:10.50>word\n");
        Assert.Equal(2, repeated.Count);
        Assert.Equal("chorus word", repeated[0].Text);
        Assert.Equal(10, repeated[0].Time);
        Assert.Equal(30, repeated[1].Time);

        var single = LrcParser.Parse("[00:10.00]hello <00:10.60>world <00:11.20>now\n");
        Assert.NotNull(single[0].Words);
        Assert.Equal(3, single[0].Words!.Count);
        Assert.Equal(10.0, single[0].Words![0].Time);
        Assert.Equal(10.6, single[0].Words![1].Time);
        Assert.Equal(11.2, single[0].Words![2].Time);
    }

    [Fact]
    public void OffsetTagMovesLyricsEarlier()
    {
        var lines = LrcParser.Parse("[offset:+500]\n[00:02.00]a\n");
        Assert.Equal(1.5, lines[0].Time, 4);
    }

    [Fact]
    public void LineAtFindsThePlayingLine()
    {
        var lines = LrcParser.Parse("[00:01.00]a\n[00:03.00]b\n[00:06.00]c\n");
        Assert.Equal(-1, LyricsTimeline.LineAt(lines, 0.5));
        Assert.Equal(0, LyricsTimeline.LineAt(lines, 1));
        Assert.Equal(1, LyricsTimeline.LineAt(lines, 5.9));
        Assert.Equal(2, LyricsTimeline.LineAt(lines, 100));
    }

    [Fact]
    public void PlainLyricsSpreadAcrossSong()
    {
        var lines = LyricsTimeline.SpreadPlain("a\n\nb\nc", 200);
        Assert.Equal(3, lines.Count);
        Assert.True(lines[0].Time > 0 && lines[2].Time < 200 && lines[1].Time > lines[0].Time);
    }

    [Fact]
    public void FileNamesAndClock()
    {
        Assert.Equal(("Kanye West", "Flashing Lights"), LyricsSelector.GuessFromFilename("03 - Kanye West - Flashing Lights.mp3"));
        Assert.Equal((string.Empty, "song name"), LyricsSelector.GuessFromFilename("song_name.flac"));
        Assert.Equal("1:02", LyricsSelector.Clock(62.5));
    }

    [Fact]
    public void PickBestHitPrefersWordSyncThenSyncedThenRightLength()
    {
        static LyricHit H(long id, double d, bool synced, bool words = false) => new(
            id, "Song", "Band", "", d, HasSyncedLyrics: synced, HasPlainLyrics: true, HasWordSync: words);

        Assert.Equal(3, LyricsSelector.PickBestHit([H(1, 200, false), H(2, 230, true), H(3, 201, true)], "Song", "Band", 200)?.Id);
        Assert.Equal(2, LyricsSelector.PickBestHit([H(1, 200, true), H(2, 201, true, true)], "Song", "Band", 200)?.Id);
        Assert.Equal(1, LyricsSelector.PickBestHit([H(1, 200, true), H(2, 260, true, true)], "Song", "Band", 200)?.Id);
        Assert.Null(LyricsSelector.PickBestHit([], null, null, null));
    }

    [Fact]
    public void EstimatedWordsStayInsideLineAndInOrder()
    {
        var lines = LyricsTimeline.WithEstimatedWords(LrcParser.Parse("[00:10.00]one two three four\n[00:30.00]next"));
        var a = lines[0];
        var b = lines[1];

        Assert.Equal(4, a.Words!.Count);
        Assert.Equal(10.0, a.Words[0].Time, 4);
        for (int i = 1; i < a.Words.Count; i++)
            Assert.True(a.Words[i].Time > a.Words[i - 1].Time);
        Assert.True(a.Words[3].Time < 13.0);
        Assert.Single(b.Words!);
    }

    [Fact]
    public void EstimatedWordsAdaptToSlowSongPace()
    {
        var lines = LyricsTimeline.WithEstimatedWords(LrcParser.Parse(
            "[00:00.00]one two three four\n" +
            "[00:05.00]five six seven eight\n" +
            "[00:10.00]nine ten eleven twelve\n"));

        // Slow 5s/line song should stretch words smoothly across ~4.7s instead of finishing at 1.5s.
        Assert.True(lines[0].Words![3].Time > 3.2);
        Assert.True(lines[0].EndTime!.Value > 4.4 && lines[0].EndTime!.Value < 5.0);
    }

    [Fact]
    public void ActiveWordProgressComputesSmoothFraction()
    {
        var line = new LyricLine(10.0, "hi there", 12.0, [
            new LyricWord(10.0, "hi ", 11.0),
            new LyricWord(11.0, "there", 12.0)
        ]);

        Assert.Equal((-1, 0f), LyricsTimeline.ActiveWordProgress(line, 9.5));
        var (idx0, prog0) = LyricsTimeline.ActiveWordProgress(line, 10.5);
        Assert.Equal(0, idx0);
        Assert.Equal(0.5f, prog0, 2);

        var (idx1, prog1) = LyricsTimeline.ActiveWordProgress(line, 11.8);
        Assert.Equal(1, idx1);
        Assert.Equal(0.8f, prog1, 2);
    }
}
