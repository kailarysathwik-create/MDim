using System.Numerics;
using System.Reflection;

namespace MDim.Overlay.Rendering.Handwriting;

public sealed record HersheyGlyph(float Left, float Right, IReadOnlyList<Vector2[]> Strokes)
{
    public float Width => Math.Max(4f, Right - Left);
}

/// <summary>
/// Loads the public-domain single-stroke Hershey Script Simplex font (scripts.jhf)
/// and converts English/ASCII words into vector polylines ready for stroke-by-stroke animation.
/// </summary>
public sealed class HersheyScriptFont
{
    private readonly Dictionary<char, HersheyGlyph> _glyphs = [];

    public static HersheyScriptFont Default { get; } = LoadEmbedded();

    private static HersheyScriptFont LoadEmbedded()
    {
        var font = new HersheyScriptFont();
        var asm = Assembly.GetExecutingAssembly();
        string? resName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("scripts.jhf", StringComparison.OrdinalIgnoreCase));

        if (resName is null)
            return font;

        using var stream = asm.GetManifestResourceStream(resName);
        if (stream is null)
            return font;

        using var reader = new StreamReader(stream);
        font.Parse(reader.ReadToEnd());
        return font;
    }

    private void Parse(string content)
    {
        // Reassemble records (some glyphs wrap onto continuation lines in .jhf files).
        var records = new List<string>();
        foreach (string raw in content.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n'))
        {
            if (raw.Length == 0)
                continue;

            bool isNewRecord = raw.Length >= 8 &&
                               raw[..5].TrimStart().All(char.IsDigit) &&
                               raw.Substring(5, 3).TrimStart().All(char.IsDigit) &&
                               raw[..5].Any(char.IsDigit);

            if (isNewRecord)
                records.Add(raw);
            else if (records.Count > 0)
                records[^1] += raw;
        }

        for (int idx = 0; idx < records.Count; idx++)
        {
            char ch = (char)(32 + idx);
            if (ch > 126)
                break;

            string rec = records[idx];
            if (rec.Length < 10)
                continue;

            if (!int.TryParse(rec.AsSpan(5, 3).Trim(), out int numVertices) || numVertices <= 0)
                continue;

            string data = rec[8..];
            if (data.Length < 2)
                continue;

            int left = data[0] - 'R';
            int right = data[1] - 'R';

            var strokes = new List<Vector2[]>();
            var current = new List<Vector2>();

            int maxPairs = Math.Min(numVertices - 1, (data.Length - 2) / 2);
            for (int p = 0; p < maxPairs; p++)
            {
                char cx = data[2 + p * 2];
                char cy = data[3 + p * 2];

                if (cx == ' ' && cy == 'R')
                {
                    if (current.Count >= 2)
                        strokes.Add(current.ToArray());
                    current.Clear();
                    continue;
                }

                current.Add(new Vector2(cx - 'R', cy - 'R'));
            }

            if (current.Count >= 2)
                strokes.Add(current.ToArray());

            _glyphs[ch] = new HersheyGlyph(left, right, strokes);
        }
    }

    public (List<Vector2[]> Strokes, float Width, float TotalLength) BuildWordStrokes(string word, float scale)
    {
        var strokes = new List<Vector2[]>();
        float cursorX = 0f;
        float totalLen = 0f;

        foreach (char c in word)
        {
            if (!_glyphs.TryGetValue(c, out var g))
            {
                if (c == ' ')
                    cursorX += 11f * scale;
                else
                    cursorX += 10f * scale;
                continue;
            }

            float offsetX = cursorX - g.Left * scale;
            foreach (var rawStroke in g.Strokes)
            {
                var transformed = new Vector2[rawStroke.Length];
                for (int i = 0; i < rawStroke.Length; i++)
                {
                    var pt = new Vector2(offsetX + rawStroke[i].X * scale, rawStroke[i].Y * scale);
                    transformed[i] = pt;
                    if (i > 0)
                        totalLen += Vector2.Distance(transformed[i - 1], pt);
                }
                strokes.Add(transformed);
            }

            cursorX += g.Width * scale;
        }

        return (strokes, cursorX, totalLen);
    }

    public static bool IsLatinAsciiWord(string word)
    {
        bool hasAny = false;
        foreach (char c in word)
        {
            if (char.IsWhiteSpace(c))
                continue;
            if (c < 32 || c > 126)
                return false;
            hasAny = true;
        }
        return hasAny;
    }
}
