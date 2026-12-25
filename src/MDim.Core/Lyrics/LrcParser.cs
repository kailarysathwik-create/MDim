using System.Globalization;
using System.Text.RegularExpressions;

namespace MDim.Core.Lyrics;

/// <summary>
/// Parses standard LRC line timestamps, repeated stamps, [offset:+/-ms], instrumental gap markers,
/// and enhanced LRC inline word timestamps (&lt;mm:ss.xx&gt;).
/// Adapted from backlit lib/lrc.ts (MIT).
/// </summary>
public static partial class LrcParser
{
    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)\]")]
    private static partial Regex LineStampRegex();

    [GeneratedRegex(@"^\s*\[offset:\s*([+-]?\d+)\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetTagRegex();

    [GeneratedRegex(@"<(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)>")]
    private static partial Regex WordStampRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();

    public static List<LyricLine> Parse(string? source)
    {
        var output = new List<LyricLine>();
        if (string.IsNullOrEmpty(source))
            return output;

        double offsetSeconds = 0.0;

        foreach (string raw in source.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n'))
        {
            var offsetMatch = OffsetTagRegex().Match(raw);
            if (offsetMatch.Success &&
                double.TryParse(offsetMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double offMs))
            {
                offsetSeconds = offMs / 1000.0;
                continue;
            }

            var stamps = new List<double>();
            int end = 0;
            foreach (Match m in LineStampRegex().Matches(raw))
            {
                if (m.Index != end && !string.IsNullOrWhiteSpace(raw[end..m.Index]))
                    break;

                stamps.Add(ParseMinutesSeconds(m.Groups[1].Value, m.Groups[2].Value));
                end = m.Index + m.Length;
            }

            if (stamps.Count == 0)
                continue;

            string body = raw[end..];
            bool hasInlineWords = WordStampRegex().IsMatch(body);
            string cleanText = MultiSpaceRegex()
                .Replace(WordStampRegex().Replace(body, string.Empty), " ")
                .Trim();

            foreach (double stamp in stamps)
            {
                double lineTime = Math.Max(0.0, stamp - offsetSeconds);
                IReadOnlyList<LyricWord>? inlineWords = null;

                if (hasInlineWords && stamps.Count == 1 && cleanText.Length > 0)
                    inlineWords = ParseEnhancedWords(body, lineTime, offsetSeconds);

                output.Add(new LyricLine(lineTime, cleanText, Words: inlineWords));
            }
        }

        output.Sort((a, b) => a.Time.CompareTo(b.Time));

        // Collapse runs of empty lines into a single instrumental gap marker.
        var collapsed = new List<LyricLine>(output.Count);
        foreach (var line in output)
        {
            if (!string.IsNullOrEmpty(line.Text) ||
                collapsed.Count == 0 ||
                !string.IsNullOrEmpty(collapsed[^1].Text))
            {
                collapsed.Add(line);
            }
        }

        return collapsed;
    }

    private static IReadOnlyList<LyricWord>? ParseEnhancedWords(string body, double lineTime, double offsetSeconds)
    {
        var matches = WordStampRegex().Matches(body);
        if (matches.Count == 0)
            return null;

        var words = new List<LyricWord>();
        int cursor = 0;
        double currentWordTime = lineTime;

        foreach (Match m in matches)
        {
            if (m.Index > cursor)
            {
                string chunk = body[cursor..m.Index].Trim();
                if (chunk.Length > 0)
                {
                    words.Add(new LyricWord(currentWordTime, chunk + " "));
                }
            }

            currentWordTime = Math.Max(0.0, ParseMinutesSeconds(m.Groups[1].Value, m.Groups[2].Value) - offsetSeconds);
            cursor = m.Index + m.Length;
        }

        if (cursor < body.Length)
        {
            string tail = body[cursor..].Trim();
            if (tail.Length > 0)
                words.Add(new LyricWord(currentWordTime, tail));
        }

        if (words.Count == 0)
            return null;

        // Populate EndTime from next word's start where available.
        for (int i = 0; i < words.Count - 1; i++)
        {
            double nextT = words[i + 1].Time;
            if (nextT > words[i].Time)
                words[i] = words[i] with { EndTime = nextT };
        }

        return words;
    }

    private static double ParseMinutesSeconds(string minStr, string secStr)
    {
        double minutes = double.Parse(minStr, CultureInfo.InvariantCulture);
        double seconds = double.Parse(secStr.Replace(':', '.'), CultureInfo.InvariantCulture);
        return minutes * 60.0 + seconds;
    }
}
