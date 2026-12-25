using System.Text.RegularExpressions;

namespace MDim.Core.Lyrics;

/// <summary>
/// Pure timing, word-estimation, and binary search helpers for lyric playback.
/// Adapted from backlit lib/lrc.ts (MIT).
/// </summary>
public static partial class LyricsTimeline
{
    [GeneratedRegex(@"(?<=\s)")]
    private static partial Regex AfterWhitespaceRegex();

    public static List<LyricLine> SpreadPlain(string? source, double duration)
    {
        if (string.IsNullOrWhiteSpace(source))
            return [];

        var lines = source
            .Replace("\r", string.Empty, StringComparison.Ordinal)
            .Split('\n')
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();

        if (lines.Count == 0)
            return [];

        double dur = duration > 1 ? duration : 180;
        double start = Math.Min(12.0, dur * 0.08);
        double span = Math.Max(1.0, dur - start - Math.Min(10.0, dur * 0.06));

        var result = new List<LyricLine>(lines.Count);
        for (int i = 0; i < lines.Count; i++)
            result.Add(new LyricLine(start + (span * i) / lines.Count, lines[i]));

        return result;
    }

    public static int LineAt(IReadOnlyList<LyricLine> lines, double timeSeconds)
    {
        int lo = 0;
        int hi = lines.Count - 1;
        int ans = -1;

        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (lines[mid].Time <= timeSeconds)
            {
                ans = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return ans;
    }

    /// <summary>
    /// Ensures every non-empty line has word timestamps matched to the song's real pace.
    /// Computes median seconds-per-word across neighboring lines so slow ballads stretch smoothly
    /// and fast tracks highlight briskly, while still capping truly long instrumental breaks.
    /// Uses grapheme cluster length so Indic scripts (Telugu/Hindi) are weighted fairly.
    /// </summary>
    public static List<LyricLine> WithEstimatedWords(IReadOnlyList<LyricLine> lines)
    {
        var result = new List<LyricLine>(lines.Count);
        double songSecPerWord = EstimateSongSecondsPerWord(lines);

        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Words is { Count: > 0 } || string.IsNullOrWhiteSpace(line.Text))
            {
                result.Add(line);
                continue;
            }

            var parts = AfterWhitespaceRegex()
                .Split(line.Text)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .ToList();

            if (parts.Count == 0)
            {
                result.Add(line);
                continue;
            }

            double nextTime = i + 1 < lines.Count ? lines[i + 1].Time : line.Time + Math.Max(3.5, parts.Count * songSecPerWord);
            double rawGap = Math.Max(0.4, (line.EndTime ?? nextTime) - line.Time);
            // Allow normal sung lines to match the song's real median pace; cap true instrumental breaks.
            double maxNaturalSpan = Math.Max(1.0, parts.Count * songSecPerWord * 1.45);
            double span = Math.Max(0.4, Math.Min(rawGap, maxNaturalSpan) * 0.94);

            var weights = new double[parts.Count];
            double total = 0;
            for (int j = 0; j < parts.Count; j++)
            {
                int clusters = new System.Globalization.StringInfo(parts[j].Trim()).LengthInTextElements;
                weights[j] = 1.0 + Math.Max(1, clusters) * 0.22;
                total += weights[j];
            }

            double acc = 0;
            var words = new List<LyricWord>(parts.Count);
            for (int j = 0; j < parts.Count; j++)
            {
                double start = line.Time + (span * acc) / total;
                acc += weights[j];
                double end = line.Time + (span * acc) / total;
                string txt = parts[j].EndsWith(' ') ? parts[j] : (j == parts.Count - 1 ? parts[j] : parts[j] + " ");
                words.Add(new LyricWord(start, txt, end));
            }

            result.Add(line with { Words = words, EndTime = line.EndTime ?? (line.Time + span) });
        }

        return result;
    }

    private static double EstimateSongSecondsPerWord(IReadOnlyList<LyricLine> lines)
    {
        var samples = new List<double>();
        for (int i = 0; i < lines.Count - 1; i++)
        {
            var cur = lines[i];
            if (string.IsNullOrWhiteSpace(cur.Text))
                continue;

            double gap = lines[i + 1].Time - cur.Time;
            if (gap < 0.6 || gap > 14.0)
                continue;

            int wc = AfterWhitespaceRegex().Split(cur.Text).Count(p => !string.IsNullOrWhiteSpace(p));
            if (wc >= 2)
                samples.Add(gap / wc);
        }

        if (samples.Count == 0)
            return 0.52;

        samples.Sort();
        double median = samples[samples.Count / 2];
        return Math.Clamp(median, 0.24, 1.35);
    }

    public static int WordsAt(LyricLine? line, double timeSeconds)
    {
        if (line?.Words is not { Count: > 0 } words)
            return !string.IsNullOrEmpty(line?.Text) ? int.MaxValue : 0;

        int n = 0;
        for (int i = 0; i < words.Count; i++)
        {
            if (words[i].Time <= timeSeconds)
                n++;
            else
                break;
        }

        return n;
    }

    /// <summary>
    /// Computes the active word index and smooth progress (0..1) within that word at timeSeconds.
    /// </summary>
    public static (int WordIndex, float WordProgress) ActiveWordProgress(LyricLine? line, double timeSeconds)
    {
        if (line?.Words is not { Count: > 0 } words)
            return (-1, 0f);

        int count = WordsAt(line, timeSeconds);
        if (count <= 0)
            return (-1, 0f);

        int idx = Math.Min(count - 1, words.Count - 1);
        var w = words[idx];
        double fallbackEnd = idx + 1 < words.Count
            ? words[idx + 1].Time
            : (line.EndTime ?? (w.Time + 0.45));

        double end = w.GetEffectiveEnd(fallbackEnd);
        double duration = Math.Max(0.06, end - w.Time);
        float progress = (float)Math.Clamp((timeSeconds - w.Time) / duration, 0.0, 1.0);
        return (idx, progress);
    }
}
