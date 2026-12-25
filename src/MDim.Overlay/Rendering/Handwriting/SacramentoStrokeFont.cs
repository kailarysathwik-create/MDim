using System.Numerics;
using System.Reflection;
using System.Text.Json;

namespace MDim.Overlay.Rendering.Handwriting;

public sealed record StrokeGlyphData(float Advance, IReadOnlyList<Vector2[]> Strokes);

public sealed record PreparedStrokeSegment(Vector2 A, Vector2 B, float StartT, float EndT, float CurvatureWeight);

public sealed class PreparedWordStroke
{
    public string Text { get; init; } = string.Empty;
    public float AdvanceWidth { get; init; }
    public float OffsetX { get; set; }
    public float OffsetY { get; set; }
    public List<PreparedStrokeSegment> Segments { get; } = [];
    public float TotalWeightedTime { get; set; }
    public double WordStart { get; init; }
    public double WordEnd { get; init; }
}

/// <summary>
/// Loads editable Sacramento centre-line strokes (sacramento-centerlines.json)
/// with curvature-weighted timing (slows on tight curves, quick pen lifts between strokes).
/// </summary>
public sealed class SacramentoStrokeFont
{
    private readonly Dictionary<char, StrokeGlyphData> _glyphs = [];

    public static SacramentoStrokeFont Default { get; } = LoadEmbedded();

    public int GlyphCount => _glyphs.Count;

    private static SacramentoStrokeFont LoadEmbedded()
    {
        var font = new SacramentoStrokeFont();
        var asm = Assembly.GetExecutingAssembly();
        string? res = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("sacramento-centerlines.json", StringComparison.OrdinalIgnoreCase));
        if (res is null)
            return font;

        using var stream = asm.GetManifestResourceStream(res);
        if (stream is null)
            return font;

        font.Parse(stream);
        return font;
    }

    private void Parse(Stream stream)
    {
        using var doc = JsonDocument.Parse(stream);
        if (!doc.RootElement.TryGetProperty("glyphs", out var glyphsObj))
            return;

        foreach (var prop in glyphsObj.EnumerateObject())
        {
            if (prop.Name.Length != 1)
                continue;

            char ch = prop.Name[0];
            float advance = prop.Value.TryGetProperty("advance", out var adv) ? adv.GetSingle() : 0.35f;
            var strokes = new List<Vector2[]>();

            if (prop.Value.TryGetProperty("strokes", out var arr))
            {
                foreach (var strokeEl in arr.EnumerateArray())
                {
                    var pts = new List<Vector2>();
                    foreach (var ptEl in strokeEl.EnumerateArray())
                    {
                        pts.Add(new Vector2(ptEl[0].GetSingle(), ptEl[1].GetSingle()));
                    }
                    if (pts.Count >= 2)
                        strokes.Add(pts.ToArray());
                }
            }

            _glyphs[ch] = new StrokeGlyphData(advance, strokes);
        }
    }

    public PreparedWordStroke BuildWord(string word, float fontSize, double wordStart, double wordEnd)
    {
        var pw = new PreparedWordStroke
        {
            Text = word,
            WordStart = wordStart,
            WordEnd = wordEnd
        };

        float cursorX = 0f;
        float tCursor = 0f;

        foreach (char ch in word)
        {
            if (!_glyphs.TryGetValue(ch, out var g))
            {
                cursorX += (ch == ' ' ? 0.28f : 0.32f) * fontSize;
                continue;
            }

            for (int si = 0; si < g.Strokes.Count; si++)
            {
                var pts = g.Strokes[si];
                for (int i = 1; i < pts.Length; i++)
                {
                    var a = new Vector2(cursorX + pts[i - 1].X * fontSize, pts[i - 1].Y * fontSize);
                    var b = new Vector2(cursorX + pts[i].X * fontSize, pts[i].Y * fontSize);
                    float len = Vector2.Distance(a, b);
                    if (len <= 0.2f)
                        continue;

                    // Compute turning angle to slow down naturally on curves.
                    float curveFactor = 1.0f;
                    if (i + 1 < pts.Length)
                    {
                        var v1 = Vector2.Normalize(pts[i] - pts[i - 1]);
                        var v2 = Vector2.Normalize(pts[i + 1] - pts[i]);
                        float dot = Math.Clamp(Vector2.Dot(v1, v2), -1f, 1f);
                        float turn = MathF.Acos(dot) / MathF.PI; // 0 = straight, 1 = hairpin
                        curveFactor = 1.0f + turn * 1.45f;
                    }

                    float dt = len * curveFactor;
                    pw.Segments.Add(new PreparedStrokeSegment(a, b, tCursor, tCursor + dt, curveFactor));
                    tCursor += dt;
                }

                // Quick pen lift between separate strokes within a letter.
                if (si < g.Strokes.Count - 1)
                    tCursor += fontSize * 0.08f;
            }

            // Slightly shorter quick pen lift between letters.
            tCursor += fontSize * 0.055f;
            cursorX += g.Advance * fontSize;
        }

        pw.TotalWeightedTime = Math.Max(0.001f, tCursor);
        return new PreparedWordStroke
        {
            Text = pw.Text,
            AdvanceWidth = cursorX,
            TotalWeightedTime = pw.TotalWeightedTime,
            WordStart = wordStart,
            WordEnd = wordEnd
        }.CopySegmentsFrom(pw);
    }

    /// <summary>
    /// Computes non-linear write progress (0..1) from song time so fast words write quickly,
    /// long held notes finish smoothly and hold with breathing glow — never linear stretching.
    /// </summary>
    public static (float WriteT, bool IsHolding, float HoldAge) ComputeWriteState(
        double songTime,
        double wordStart,
        double wordEnd)
    {
        double elapsed = songTime - wordStart;
        if (elapsed <= 0.0)
            return (0f, false, 0f);

        double wordDur = Math.Max(0.18, wordEnd - wordStart);
        // Cap writing phase at natural hand speed (~1.25s max), leave tail for held glow.
        double writeDur = Math.Clamp(wordDur * 0.80, 0.22, 1.25);

        if (elapsed >= writeDur)
            return (1f, true, (float)(elapsed - writeDur));

        // Smooth ease-in-out quint/cubic hybrid so pen accelerates gently and settles smoothly.
        float linear = (float)(elapsed / writeDur);
        float eased = linear < 0.5f
            ? 2f * linear * linear
            : 1f - MathF.Pow(-2f * linear + 2f, 2f) * 0.5f;

        return (Math.Clamp(eased, 0f, 1f), false, 0f);
    }

    public static bool IsLatinAscii(string text)
    {
        bool any = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c)) continue;
            if (c < 32 || c > 126) return false;
            any = true;
        }
        return any;
    }
}

internal static class PreparedWordStrokeExtensions
{
    public static PreparedWordStroke CopySegmentsFrom(this PreparedWordStroke target, PreparedWordStroke source)
    {
        target.Segments.AddRange(source.Segments);
        return target;
    }
}
