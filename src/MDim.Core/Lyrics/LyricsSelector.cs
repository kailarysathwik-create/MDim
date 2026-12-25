using System.Text;
using System.Text.RegularExpressions;

namespace MDim.Core.Lyrics;

/// <summary>
/// Track matching and filename helpers for LRCLIB hit ranking.
/// Adapted from backlit lib/lrc.ts (MIT).
/// </summary>
public static partial class LyricsSelector
{
    [GeneratedRegex(@"\.[a-z0-9]{2,5}$", RegexOptions.IgnoreCase)]
    private static partial Regex ExtensionRegex();

    [GeneratedRegex(@"^\d{1,3}[\s.\-]+")]
    private static partial Regex TrackNumberPrefixRegex();

    [GeneratedRegex(@"\s+[-–—]\s+")]
    private static partial Regex DashSeparatorRegex();

    [GeneratedRegex(@"\(.*?\)|\[.*?\]|\s(feat|ft)\..*$", RegexOptions.IgnoreCase)]
    private static partial Regex NoiseTagRegex();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonAlnumRegex();

    public static LyricsKind GetKind(LyricHit hit)
    {
        if (hit.HasWordSync) return LyricsKind.Words;
        if (hit.HasSyncedLyrics || !string.IsNullOrWhiteSpace(hit.SyncedLyrics)) return LyricsKind.Lines;
        if (hit.HasPlainLyrics || !string.IsNullOrWhiteSpace(hit.PlainLyrics)) return LyricsKind.Plain;
        return LyricsKind.None;
    }

    public static string NormalizeTitle(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        string decomposed = value.ToLowerInvariant().Normalize(NormalizationForm.FormKD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (char c in decomposed)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }

        string cleaned = NoiseTagRegex().Replace(sb.ToString(), string.Empty);
        cleaned = NonAlnumRegex().Replace(cleaned, " ").Trim();
        return cleaned;
    }

    public static LyricHit? PickBestHit(
        IReadOnlyList<LyricHit> hits,
        string? title,
        string? artist,
        double? durationSeconds)
    {
        if (hits.Count == 0)
            return null;

        string wt = NormalizeTitle(title);
        string wa = NormalizeTitle(artist).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;

        double Score(LyricHit h)
        {
            double s = GetKind(h) switch
            {
                LyricsKind.Words => 120,
                LyricsKind.Lines => 100,
                LyricsKind.Plain => 30,
                _ => 0
            };

            if (h.Instrumental)
                s -= 50;

            string ht = NormalizeTitle(h.TrackName);
            if (!string.IsNullOrEmpty(wt))
            {
                if (ht == wt) s += 40;
                else if (ht.Contains(wt, StringComparison.Ordinal) || wt.Contains(ht, StringComparison.Ordinal)) s += 20;
            }

            if (!string.IsNullOrEmpty(wa) && NormalizeTitle(h.ArtistName).Contains(wa, StringComparison.Ordinal))
                s += 25;

            if (durationSeconds is > 0 && h.Duration > 0)
            {
                double diff = Math.Abs(h.Duration - durationSeconds.Value);
                if (diff <= 2.0) s += 15;
                else if (diff <= 4.0) s -= diff * 2.0;
                else s -= Math.Min(120, 12 + diff * 5.0);
            }

            return s;
        }

        return hits.OrderByDescending(Score).First();
    }

    public static (string Artist, string Title) GuessFromFilename(string filename)
    {
        string b = ExtensionRegex().Replace(filename, string.Empty);
        b = b.Replace('_', ' ');
        b = TrackNumberPrefixRegex().Replace(b, string.Empty).Trim();

        var parts = DashSeparatorRegex().Split(b);
        if (parts.Length >= 2)
            return (parts[0].Trim(), string.Join(" - ", parts.Skip(1)).Trim());

        return (string.Empty, b);
    }

    public static string Clock(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0)
            seconds = 0;

        int m = (int)(seconds / 60);
        int s = (int)(seconds % 60);
        return $"{m}:{s:D2}";
    }
}
