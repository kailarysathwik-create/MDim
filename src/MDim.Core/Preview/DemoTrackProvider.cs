using MDim.Core.Palette;

namespace MDim.Core.Preview;

/// <summary>
/// Built-in original demo track with made-up word-synced lyrics (English + Telugu + Hindi)
/// for preview mode, testing script shaping, and lyric object cues.
/// </summary>
public static class DemoTrackProvider
{
    public const string Title = "Midnight Signal (Demo)";
    public const string Artist = "MDim Studio";
    public const double DurationSeconds = 40.0;

    public static readonly (RgbColor C0, RgbColor C1, RgbColor C2) Palette =
        (new RgbColor(255, 46, 91), new RgbColor(138, 66, 255), new RgbColor(0, 212, 255));

    public static Lyrics.LyricDocument CreateDemoLyrics()
    {
        var raw = new List<Lyrics.LyricLine>
        {
            new(0.5, "Soft rain taps the window glass", 4.0),
            new(4.3, "A glowing moon drifts through the night", 8.0),
            new(8.3, "Fireflies rise beneath the star light", 12.0),
            new(12.3, "ప్రేమ వాన కురిసే చందమామ రాత్రి", 16.5),
            new(16.8, "प्यार की बारिश में चाँद चमकता है", 21.0),
            new(21.3, "Paper birds cross the ember sky", 25.0),
            new(25.3, "Silver flower petals float away", 29.0),
            new(29.5, "", 31.2), // instrumental pause
            new(31.5, "Hold the beat until the heart remembers", 35.8),
            new(36.0, "Every spark fades softly into dawn", 39.5)
        };

        return new Lyrics.LyricDocument(
            Lyrics.LyricsTimeline.WithEstimatedWords(raw),
            Lyrics.LyricsKind.Words,
            "mdim:demo");
    }
}
