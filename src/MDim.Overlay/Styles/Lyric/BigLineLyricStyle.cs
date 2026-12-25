using System.Numerics;
using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric;

/// <summary>
/// Large centered lyric line with smooth word-by-word palette fill, subtle backdrop legibility glow,
/// animated dots during instrumental breaks, and a soft preview of the next line.
/// </summary>
public sealed class BigLineLyricStyle : ID2DLyricStyle
{
    public string Id => "big-line";
    public string DisplayName => "Big Line";
    public string Description => "Large centered line filling word by word with the active palette.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;

    private IDWriteTextFormat? _mainFormat;
    private IDWriteTextFormat? _nextFormat;
    private float _lastDpi;
    private float _lastHeight;

    private int _cachedLineIndex = int.MinValue;
    private string _cachedLineText = string.Empty;
    private double _lineEnteredAt;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        if (frame.Lines is not { Count: > 0 } lines)
            return;

        EnsureFormats(ctx.DWrite, frame.ViewportHeight, frame.DpiScale);
        if (_mainFormat is null || _nextFormat is null)
            return;

        var canvas = ctx.Canvas;
        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float maxW = Math.Min(w * 0.78f, 1180f);
        float left = (w - maxW) * 0.5f;
        float centerY = h * 0.72f;

        int lineIdx = frame.CurrentLineIndex;
        var current = frame.CurrentLine;

        if (lineIdx != _cachedLineIndex || !string.Equals(current?.Text ?? string.Empty, _cachedLineText, StringComparison.Ordinal))
        {
            _cachedLineIndex = lineIdx;
            _cachedLineText = current?.Text ?? string.Empty;
            _lineEnteredAt = frame.ElapsedSeconds;
        }

        float age = (float)Math.Max(0.0, frame.ElapsedSeconds - _lineEnteredAt);
        float enterT = Math.Clamp(age / 0.28f, 0f, 1f);
        float ease = 1f - MathF.Pow(1f - enterT, 3f);
        float slideY = (1f - ease) * 18f;

        // Before first line: quietly tease the first non-empty lyric line.
        if (current is null)
        {
            var first = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.Text));
            if (first is null)
                return;

            using var teaseBrush = canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.34f));
            DrawShadowedText(canvas, first.Text, _mainFormat, new Rect(left, centerY - 50f, maxW, 110f), teaseBrush, 0.35f);
            return;
        }

        // Instrumental gap marker: three gentle pulsing dots.
        if (string.IsNullOrWhiteSpace(current.Text))
        {
            DrawInstrumentalDots(canvas, w * 0.5f, centerY, frame.Color0, frame.Color1, frame.ElapsedSeconds);
            return;
        }

        float mainFontSize = _mainFormat.FontSize;
        var layoutRect = new Rect(left, centerY - mainFontSize * 1.4f + slideY, maxW, mainFontSize * 2.8f);

        using var layout = ctx.DWrite.CreateTextLayout(current.Text, _mainFormat, maxW, mainFontSize * 2.8f);
        var metrics = layout.Metrics;
        float textTop = centerY - metrics.Height * 0.5f + slideY;
        var drawOrigin = new Vector2(left, textTop);

        // Soft dark shadow for crisp readability over any wallpaper or window.
        using var shadowBrush = canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.55f * ease));
        canvas.DrawTextLayout(drawOrigin + new Vector2(0f, 3f), layout, shadowBrush, DrawTextOptions.None);
        canvas.DrawTextLayout(drawOrigin + new Vector2(2f, 2f), layout, shadowBrush, DrawTextOptions.None);

        // Base unsung layer.
        using var dimBrush = canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.30f * ease));
        canvas.DrawTextLayout(drawOrigin, layout, dimBrush, DrawTextOptions.None);

        // Word-by-word palette fill.
        var words = current.Words;
        if (words is null || words.Count == 0 || frame.WordIndex < 0)
        {
            // No word timing yet: smoothly light the whole line.
            if (frame.WordIndex < 0 && words is { Count: > 0 })
            {
                // waiting for first word
            }
            else
            {
                using var fullBrush = canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.96f * ease));
                canvas.DrawTextLayout(drawOrigin, layout, fullBrush, DrawTextOptions.None);
            }
        }
        else
        {
            DrawWordFill(canvas, layout, drawOrigin, current.Text, words, frame.WordIndex, frame.WordProgress, frame.Color0, frame.Color1, ease);
        }

        // Next line preview underneath.
        int nextIdx = lineIdx + 1;
        if (nextIdx >= 0 && nextIdx < lines.Count && !string.IsNullOrWhiteSpace(lines[nextIdx].Text))
        {
            var nextRect = new Rect(left, textTop + metrics.Height + 10f, maxW, mainFontSize * 1.4f);
            using var nextBrush = canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.28f * ease));
            DrawShadowedText(canvas, lines[nextIdx].Text, _nextFormat, nextRect, nextBrush, 0.28f * ease);
        }
    }

    private static void DrawWordFill(
        ID2D1DeviceContext canvas,
        IDWriteTextLayout layout,
        Vector2 origin,
        string lineText,
        IReadOnlyList<LyricWord> words,
        int activeWordIdx,
        float wordProgress,
        RgbColor c0,
        RgbColor c1,
        float alpha)
    {
        var hitColor = RgbColor.Lerp(c0, RgbColor.White, 0.42f);
        using var sungBrush = canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.97f * alpha));
        using var glowBrush = canvas.CreateSolidColorBrush(new Color4(c0.Rf, c0.Gf, c0.Bf, 0.36f * alpha));
        using var activeBrush = canvas.CreateSolidColorBrush(new Color4(hitColor.Rf, hitColor.Gf, hitColor.Bf, 1f * alpha));

        int searchCursor = 0;
        for (int i = 0; i < words.Count && i <= activeWordIdx; i++)
        {
            string trimmed = words[i].Text.Trim();
            if (trimmed.Length == 0)
                continue;

            int pos = lineText.IndexOf(trimmed, searchCursor, StringComparison.Ordinal);
            if (pos < 0)
                pos = lineText.IndexOf(trimmed, searchCursor, StringComparison.OrdinalIgnoreCase);
            if (pos < 0)
                continue;

            searchCursor = pos + trimmed.Length;
            var regions = layout.HitTestTextRange((uint)pos, (uint)trimmed.Length, origin.X, origin.Y);
            bool isActive = i == activeWordIdx;
            float fillFraction = isActive ? Math.Clamp(wordProgress, 0.05f, 1f) : 1f;

            foreach (var r in regions)
            {
                float rw = Math.Max(1f, r.Width);
                float clipW = rw * fillFraction;
                var clipRect = new Rect(r.Left - 2f, r.Top - 6f, clipW + 4f, r.Height + 12f);

                canvas.PushAxisAlignedClip(clipRect, AntialiasMode.PerPrimitive);
                if (isActive)
                {
                    canvas.DrawTextLayout(origin + new Vector2(0f, 0f), layout, glowBrush, DrawTextOptions.None);
                    canvas.DrawTextLayout(origin, layout, activeBrush, DrawTextOptions.None);
                }
                else
                {
                    canvas.DrawTextLayout(origin, layout, sungBrush, DrawTextOptions.None);
                }
                canvas.PopAxisAlignedClip();
            }
        }
    }

    private static void DrawInstrumentalDots(
        ID2D1DeviceContext canvas,
        float cx,
        float cy,
        RgbColor c0,
        RgbColor c1,
        double time)
    {
        for (int i = 0; i < 3; i++)
        {
            float phase = (float)(time * 3.2 - i * 0.55);
            float pulse = 0.5f + 0.5f * MathF.Sin(phase);
            float radius = 5f + pulse * 2.5f;
            float x = cx + (i - 1) * 26f;
            float y = cy - pulse * 6f;
            var col = RgbColor.Lerp(c0, c1, i * 0.5f);
            using var brush = canvas.CreateSolidColorBrush(new Color4(col.Rf, col.Gf, col.Bf, 0.35f + pulse * 0.6f));
            canvas.FillEllipse(new Ellipse(new Vector2(x, y), radius, radius), brush);
        }
    }

    private static void DrawShadowedText(
        ID2D1DeviceContext canvas,
        string text,
        IDWriteTextFormat format,
        Rect rect,
        ID2D1Brush brush,
        float shadowAlpha)
    {
        using var shadow = canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, shadowAlpha));
        canvas.DrawText(text, format, new Rect(rect.X, rect.Y + 2f, rect.Width, rect.Height), shadow);
        canvas.DrawText(text, format, rect, brush);
    }

    private void EnsureFormats(IDWriteFactory dwrite, float viewportHeight, float dpiScale)
    {
        if (_mainFormat is not null &&
            Math.Abs(_lastHeight - viewportHeight) < 2f &&
            Math.Abs(_lastDpi - dpiScale) < 0.05f)
        {
            return;
        }

        _mainFormat?.Dispose();
        _nextFormat?.Dispose();

        _lastHeight = viewportHeight;
        _lastDpi = dpiScale;

        float mainSize = Math.Clamp(viewportHeight * 0.068f, 34f, 68f);
        float nextSize = Math.Clamp(mainSize * 0.48f, 18f, 32f);

        _mainFormat = dwrite.CreateTextFormat("Segoe UI", null, FontWeight.Bold, FontStyle.Normal, FontStretch.Normal, mainSize, "");
        _mainFormat.TextAlignment = TextAlignment.Center;
        _mainFormat.ParagraphAlignment = ParagraphAlignment.Near;
        _mainFormat.WordWrapping = WordWrapping.Wrap;

        _nextFormat = dwrite.CreateTextFormat("Segoe UI", null, FontWeight.Medium, FontStyle.Normal, FontStretch.Normal, nextSize, "");
        _nextFormat.TextAlignment = TextAlignment.Center;
        _nextFormat.ParagraphAlignment = ParagraphAlignment.Near;
        _nextFormat.WordWrapping = WordWrapping.Wrap;
    }
}
