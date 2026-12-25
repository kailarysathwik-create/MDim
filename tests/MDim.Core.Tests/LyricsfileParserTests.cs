using MDim.Core.Lyrics;
using Xunit;

namespace MDim.Core.Tests;

public sealed class LyricsfileParserTests
{
    [Fact]
    public void ParsesYamlLinesWordsAndGapMarker()
    {
        const string yaml = """
            version: "1.0"
            lines:
              - text: "hello there"
                start_ms: 1000
                end_ms: 2500
                words:
                  - text: "hello "
                    start_ms: 1000
                  - text: "there"
                    start_ms: 1600
              - text: "after a break"
                start_ms: 15000
                end_ms: 17000
                words: []
            """;

        var lines = LyricsfileParser.Parse(yaml);

        Assert.Equal(3, lines.Count);
        Assert.Equal(2, lines[0].Words!.Count);
        Assert.Equal(string.Empty, lines[1].Text);
        Assert.Equal(1, LyricsTimeline.WordsAt(lines[0], 1.2));
        Assert.Equal(2, LyricsTimeline.WordsAt(lines[0], 9.0));
        Assert.Empty(LyricsfileParser.Parse(null));
    }

    [Fact]
    public void HandlesRelativeWordOffsetsFromLrclib()
    {
        const string yaml = """
            version: "1.0"
            lines:
              - text: "This was"
                start_ms: 6629
                end_ms: 9010
                words:
                  - text: "This "
                    start_ms: 290
                  - text: "was"
                    start_ms: 536
            """;

        var lines = LyricsfileParser.Parse(yaml);
        Assert.Single(lines);
        Assert.Equal(6.919, lines[0].Words![0].Time, 3);
        Assert.Equal(7.165, lines[0].Words![1].Time, 3);
    }
}
