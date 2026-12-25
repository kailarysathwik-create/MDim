namespace MDim.Core.Lyrics;

public enum LyricsKind
{
    None,
    Plain,
    Lines,
    Words,
    Estimated
}

public sealed record LyricWord(double Time, string Text, double? EndTime = null)
{
    public double GetEffectiveEnd(double fallbackEnd) =>
        EndTime is { } e && e > Time ? e : Math.Max(Time + 0.08, fallbackEnd);
}

public sealed record LyricLine(
    double Time,
    string Text,
    double? EndTime = null,
    IReadOnlyList<LyricWord>? Words = null,
    IReadOnlyList<ObjectCue>? ObjectCues = null);

/// <summary>
/// Pre-computed object trigger attached once when lyrics load (never matched per frame).
/// </summary>
public sealed record ObjectCue(int WordIndex, string Category, string MatchedToken);

public sealed record LyricDocument(
    IReadOnlyList<LyricLine> Lines,
    LyricsKind Kind,
    string Source = "")
{
    public static LyricDocument Empty { get; } = new([], LyricsKind.None);
}

public sealed record LyricHit(
    long Id,
    string TrackName,
    string ArtistName,
    string AlbumName,
    double Duration,
    bool Instrumental = false,
    bool HasWordSync = false,
    bool HasSyncedLyrics = false,
    bool HasPlainLyrics = false,
    string? SyncedLyrics = null,
    string? PlainLyrics = null,
    string? LyricsFile = null);
