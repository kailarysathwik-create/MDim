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
    /// Ensures every non-empty line has word timestamps, estimating at a natural singing pace
    /// when real word sync is absent (never stretching across long instrumental gaps).
    /// </summary>
    public static List<LyricLine> WithEstimatedWords(IReadOnlyList<LyricLine> lines)
    {
        var result = new List<LyricLine>(lines.Count);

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

            double nextTime = i + 1 < lines.Count ? lines[i + 1].Time : line.Time + 6.0;
            double lineEnd = line.EndTime ?? nextTime;
            double pace = Math.Max(1.1, parts.Count * 0.38);
            double span = Math.Max(0.4, Math.Min(Math.Max(0.4, lineEnd - line.Time), pace) * 0.92);

            var weights = new double[parts.Count];
            double total = 0;
            for (int j = 0; j < parts.Count; j++)
            {
                weights[j] = 1.0 + parts[j].Trim().Length * 0.18;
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
