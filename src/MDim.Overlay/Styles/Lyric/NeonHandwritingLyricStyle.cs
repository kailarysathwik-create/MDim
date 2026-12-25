using System.Numerics;
using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using MDim.Overlay.Rendering.Handwriting;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric;

/// <summary>
/// Neon tube handwriting style: English uses public-domain single-stroke Hershey Script paths;
/// Telugu, Hindi, and other scripts shape via DirectWrite and trace glyph outlines without breaking conjuncts.
/// </summary>
public sealed class NeonHandwritingLyricStyle : ID2DLyricStyle
{
    public string Id => "neon-handwriting";
    public string DisplayName => "Neon Handwriting";
    public string Description => "Stroke-by-stroke glowing neon script (Hershey EN + DirectWrite Indic outlines).";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;

    private sealed class PreparedWord
    {
        public string Text { get; init; } = string.Empty;
        public bool IsHershey { get; init; }
        public List<Vector2[]> Strokes { get; init; } = [];
        public float TotalLength { get; init; }
        public float Width { get; init; }
        public float OffsetX { get; set; }
        public float OffsetY { get; set; }
    }

    private readonly List<PreparedWord> _currentWords = [];
    private List<PreparedWord> _previousWords = [];
    private int _cachedLineIdx = int.MinValue;
    private float _cachedHeight;
    private double _lineSwitchedAt;
    private double _lastWordActivatedAt;
    private int _lastWordIdx = -1;

    private IDWriteTextFormat? _indicFormat;
    private ID2D1StrokeStyle? _roundStroke;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        if (frame.CurrentLine is null)
            return;

        EnsureResources(ctx.Canvas, ctx.DWrite, frame.ViewportHeight);

        if (frame.CurrentLineIndex != _cachedLineIdx || Math.Abs(_cachedHeight - frame.ViewportHeight) > 4f)
        {
            _previousWords = [.. _currentWords];
            _currentWords.Clear();
            _cachedLineIdx = frame.CurrentLineIndex;
            _cachedHeight = frame.ViewportHeight;
            _lineSwitchedAt = frame.ElapsedSeconds;
            _lastWordIdx = -1;

            if (!string.IsNullOrWhiteSpace(frame.CurrentLine.Text))
                PrepareLine(ctx.DWrite, frame.CurrentLine, frame.ViewportWidth, frame.ViewportHeight);
        }

        if (frame.WordIndex != _lastWordIdx && frame.WordIndex >= 0)
        {
            _lastWordIdx = frame.WordIndex;
            _lastWordActivatedAt = frame.ElapsedSeconds;
        }

        // Previous line softly dims and fades above.
        float sinceSwitch = (float)Math.Max(0.0, frame.ElapsedSeconds - _lineSwitchedAt);
        float prevFade = Math.Clamp(0.28f * (1f - sinceSwitch / 2.6f), 0f, 0.28f);
        if (prevFade > 0.01f && _previousWords.Count > 0)
        {
            float shiftUp = -Math.Clamp(frame.ViewportHeight * 0.11f, 55f, 100f) - sinceSwitch * 12f;
            foreach (var pw in _previousWords)
                DrawNeonWord(ctx.Canvas, pw, 1f, prevFade, frame.Color1, shiftUp);
        }

        // Current line: draw each word up to exact wordProgress.
        float wordAge = (float)Math.Max(0.0, frame.ElapsedSeconds - _lastWordActivatedAt);
        for (int i = 0; i < _currentWords.Count; i++)
        {
            if (frame.WordIndex >= 0 && i > frame.WordIndex)
                break;

            var pw = _currentWords[i];
            float progress = frame.WordIndex < 0
                ? 0f
                : i < frame.WordIndex ? 1f : Math.Clamp(frame.WordProgress, 0.02f, 1f);

            // Slight neon ignition flicker during the first ~120ms when a word switches on.
            float flicker = 1f;
            if (i == frame.WordIndex && wordAge < 0.12f)
            {
                float wave = MathF.Sin(wordAge * 140f);
                flicker = wave > -0.2f ? 1f : 0.45f;
            }

            var neonCol = (i % 2 == 0) ? frame.Color0 : frame.Color1;
            DrawNeonWord(ctx.Canvas, pw, progress, flicker, neonCol, 0f);

            // Blend in glowing filled Indic text as outline completes for crystal-clear reading.
            if (!pw.IsHershey && progress > 0.45f && _indicFormat is not null)
            {
                float fillAlpha = Math.Clamp((progress - 0.45f) / 0.50f, 0f, 1f) * 0.85f * flicker;
                var hot = RgbColor.Lerp(neonCol, RgbColor.White, 0.55f);
                using var fillBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(hot.Rf, hot.Gf, hot.Bf, fillAlpha));
                var rect = new Rect(pw.OffsetX, pw.OffsetY, pw.Width + 60f, _indicFormat.FontSize * 2.0f);
                ctx.Canvas.DrawText(pw.Text, _indicFormat, rect, fillBrush);
            }
        }
    }

    private void PrepareLine(IDWriteFactory dwrite, LyricLine line, float w, float h)
    {
        var tokens = line.Words is { Count: > 0 }
            ? line.Words.Select(wd => wd.Text.Trim()).Where(s => s.Length > 0).ToList()
            : line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

        if (tokens.Count == 0)
            return;

        float hersheyScale = Math.Clamp(h / 340f, 1.4f, 3.0f);
        float spaceGap = Math.Clamp(h * 0.028f, 16f, 34f);

        float totalW = 0f;
        var built = new List<PreparedWord>(tokens.Count);

        foreach (string token in tokens)
        {
            PreparedWord pw;
            if (HersheyScriptFont.IsLatinAsciiWord(token))
            {
                var (strokes, width, len) = HersheyScriptFont.Default.BuildWordStrokes(token, hersheyScale);
                pw = new PreparedWord
                {
                    Text = token,
                    IsHershey = true,
                    Strokes = strokes,
                    TotalLength = len,
                    Width = width
                };
            }
            else
            {
                using var tempLayout = dwrite.CreateTextLayout(token, _indicFormat!, w * 0.85f, 180f);
                float width = Math.Max(20f, tempLayout.Metrics.WidthIncludingTrailingWhitespace);
                var (strokes, len) = IndicOutlineTracer.ExtractWordOutlines(dwrite, token, _indicFormat!, w * 0.85f, 180f);
                pw = new PreparedWord
                {
                    Text = token,
                    IsHershey = false,
                    Strokes = strokes,
                    TotalLength = len,
                    Width = width
                };
            }

            built.Add(pw);
            totalW += pw.Width;
        }

        totalW += Math.Max(0, built.Count - 1) * spaceGap;
        float fitScale = totalW > w * 0.88f ? (w * 0.88f) / totalW : 1f;

        float cursorX = (w - totalW * fitScale) * 0.5f;
        float centerY = h * 0.70f;

        foreach (var pw in built)
        {
            pw.OffsetX = cursorX;
            pw.OffsetY = pw.IsHershey ? centerY : (centerY - (_indicFormat!.FontSize * 0.75f));

            if (fitScale < 0.999f)
            {
                for (int s = 0; s < pw.Strokes.Count; s++)
                {
                    var pts = pw.Strokes[s];
                    for (int i = 0; i < pts.Length; i++)
                        pts[i] *= fitScale;
                }
            }

            cursorX += (pw.Width + spaceGap) * fitScale;
            _currentWords.Add(pw);
        }
    }

    private void DrawNeonWord(
        ID2D1DeviceContext canvas,
        PreparedWord word,
        float progress,
        float alpha,
        RgbColor color,
        float yShift)
    {
        if (word.Strokes.Count == 0 || word.TotalLength <= 0.1f || progress <= 0.001f)
            return;

        float maxLen = word.TotalLength * Math.Clamp(progress, 0f, 1f);
        var origin = new Vector2(word.OffsetX, word.OffsetY + yShift);

        using var bloomBrush = canvas.CreateSolidColorBrush(new Color4(color.Rf, color.Gf, color.Bf, 0.24f * alpha));
        using var glowBrush = canvas.CreateSolidColorBrush(new Color4(color.Rf, color.Gf, color.Bf, 0.65f * alpha));
        using var coreBrush = canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.98f * alpha));

        float bloomW = word.IsHershey ? 12f : 7f;
        float glowW = word.IsHershey ? 5.5f : 3.4f;
        float coreW = word.IsHershey ? 2.1f : 1.3f;

        DrawPartialStrokes(canvas, word.Strokes, origin, maxLen, bloomBrush, bloomW);
        DrawPartialStrokes(canvas, word.Strokes, origin, maxLen, glowBrush, glowW);
        DrawPartialStrokes(canvas, word.Strokes, origin, maxLen, coreBrush, coreW);
    }

    private void DrawPartialStrokes(
        ID2D1DeviceContext canvas,
        List<Vector2[]> strokes,
        Vector2 origin,
        float maxLen,
        ID2D1SolidColorBrush brush,
        float width)
    {
        float remaining = maxLen;
        foreach (var stroke in strokes)
        {
            if (remaining <= 0f)
                break;

            for (int i = 1; i < stroke.Length; i++)
            {
                Vector2 a = stroke[i - 1] + origin;
                Vector2 b = stroke[i] + origin;
                float segLen = Vector2.Distance(a, b);
                if (segLen <= 0.001f)
                    continue;

                if (segLen <= remaining)
                {
                    canvas.DrawLine(a, b, brush, width, _roundStroke);
                    remaining -= segLen;
                }
                else
                {
                    float frac = remaining / segLen;
                    Vector2 end = Vector2.Lerp(a, b, frac);
                    canvas.DrawLine(a, end, brush, width, _roundStroke);
                    remaining = 0f;
                    break;
                }
            }
        }
    }

    private void EnsureResources(ID2D1DeviceContext canvas, IDWriteFactory dwrite, float h)
    {
        if (_indicFormat is null)
        {
            float size = Math.Clamp(h * 0.072f, 36f, 68f);
            _indicFormat = dwrite.CreateTextFormat("Segoe UI", null, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, size, "");
            _indicFormat.TextAlignment = TextAlignment.Leading;
            _indicFormat.ParagraphAlignment = ParagraphAlignment.Near;
            _indicFormat.WordWrapping = WordWrapping.NoWrap;
        }

        if (_roundStroke is null)
        {
            using var factory = canvas.Factory;
            var props = new StrokeStyleProperties
            {
                StartCap = CapStyle.Round,
                EndCap = CapStyle.Round,
                LineJoin = LineJoin.Round
            };
            _roundStroke = factory.CreateStrokeStyle(props);
        }
    }
}
