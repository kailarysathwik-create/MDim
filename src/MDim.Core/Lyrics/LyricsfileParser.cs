using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace MDim.Core.Lyrics;

/// <summary>
/// Parses LRCLIB's YAML lyricsfile format carrying word-level timings (start_ms / end_ms).
/// Adapted from backlit lib/lrc.ts (MIT).
/// </summary>
public static partial class LyricsfileParser
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();

    public static List<LyricLine> Parse(string? yaml)
    {
        var output = new List<LyricLine>();
        if (string.IsNullOrWhiteSpace(yaml))
            return output;

        try
        {
            using var reader = new StringReader(yaml);
            var stream = new YamlStream();
            stream.Load(reader);
            if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlMappingNode root)
                return output;

            if (!TryGetSequence(root, "lines", out var linesNode))
                return output;

            foreach (var entry in linesNode.Children)
            {
                if (entry is not YamlMappingNode lineMap)
                    continue;

                if (!TryGetDouble(lineMap, "start_ms", out double startMs))
                    continue;

                double t = startMs / 1000.0;
                if (!double.IsFinite(t))
                    continue;

                string text = MultiSpaceRegex().Replace(GetString(lineMap, "text"), " ").Trim();
                double? end = TryGetDouble(lineMap, "end_ms", out double endMs) && double.IsFinite(endMs)
                    ? endMs / 1000.0
                    : null;

                List<LyricWord>? words = null;
                if (TryGetSequence(lineMap, "words", out var wordsNode))
                {
                    words = new List<LyricWord>(wordsNode.Children.Count);
                    foreach (var wNode in wordsNode.Children)
                    {
                        if (wNode is not YamlMappingNode wMap)
                            continue;

                        if (!TryGetDouble(wMap, "start_ms", out double wsMs))
                            continue;

                        string wText = GetString(wMap, "text");
                        if (string.IsNullOrWhiteSpace(wText))
                            continue;

                        double? wEnd = TryGetDouble(wMap, "end_ms", out double weMs) && double.IsFinite(weMs)
                            ? weMs / 1000.0
                            : null;

                        // LRCLIB lyricsfile stores word timestamps either relative to line or absolute ms.
                        double wt = wsMs / 1000.0;
                        if (end.HasValue && wt < t - 0.5 && wt <= (end.Value - t) + 1.0)
                            wt += t;

                        double? absEnd = wEnd;
                        if (absEnd.HasValue && end.HasValue && absEnd.Value < t - 0.5)
                            absEnd += t;

                        words.Add(new LyricWord(wt, wText, absEnd));
                    }

                    if (words.Count == 0)
                        words = null;
                    else
                    {
                        for (int i = 0; i < words.Count - 1; i++)
                        {
                            if (!words[i].EndTime.HasValue && words[i + 1].Time > words[i].Time)
                                words[i] = words[i] with { EndTime = words[i + 1].Time };
                        }
                        if (end.HasValue && !words[^1].EndTime.HasValue && end.Value > words[^1].Time)
                            words[^1] = words[^1] with { EndTime = end.Value };
                    }
                }

                output.Add(new LyricLine(t, text, end, words));
            }
        }
        catch
        {
            return [];
        }

        output.Sort((a, b) => a.Time.CompareTo(b.Time));

        // Insert instrumental gap marker after a line that ends well before the next line.
        var withGaps = new List<LyricLine>(output.Count + 4);
        for (int i = 0; i < output.Count; i++)
        {
            var cur = output[i];
            withGaps.Add(cur);
            if (cur.EndTime is { } end && i + 1 < output.Count && output[i + 1].Time - end > 6.0)
                withGaps.Add(new LyricLine(end + 0.8, string.Empty));
        }

        return withGaps;
    }

    private static bool TryGetSequence(YamlMappingNode map, string key, out YamlSequenceNode seq)
    {
        if (map.Children.TryGetValue(new YamlScalarNode(key), out var node) && node is YamlSequenceNode s)
        {
            seq = s;
            return true;
        }
        seq = null!;
        return false;
    }

    private static string GetString(YamlMappingNode map, string key) =>
        map.Children.TryGetValue(new YamlScalarNode(key), out var node) && node is YamlScalarNode s
            ? s.Value ?? string.Empty
            : string.Empty;

    private static bool TryGetDouble(YamlMappingNode map, string key, out double value)
    {
        if (map.Children.TryGetValue(new YamlScalarNode(key), out var node) &&
            node is YamlScalarNode s &&
            double.TryParse(s.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value))
        {
            return true;
        }
        value = 0.0;
        return false;
    }
}
