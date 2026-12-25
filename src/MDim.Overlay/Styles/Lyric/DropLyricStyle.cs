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
/// Words drop into the line from above with a small damped bounce timed to each word's start.
/// </summary>
public sealed class DropLyricStyle : ID2DLyricStyle
{
    public string Id => "drop";
    public string DisplayName => "Drop";
    public string Description => "Words fall in with a crisp spring bounce timed to word start.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;

    private IDWriteTextFormat? _format;
    private float _lastHeight;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        if (frame.CurrentLine is not { } line || string.IsNullOrWhiteSpace(line.Text))
            return;

        EnsureFormat(ctx.DWrite, frame.ViewportHeight);
        if (_format is null)
            return;

        var words = line.Words;
        if (words is null || words.Count == 0)
            return;

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float maxW = Math.Min(w * 0.80f, 1140f);
        float left = (w - maxW) * 0.5f;
        float baseY = h * 0.72f;

        using var layout = ctx.DWrite.CreateTextLayout(line.Text, _format, maxW, _format.FontSize * 2.6f);
        var metrics = layout.Metrics;
        float originY = baseY - metrics.Height * 0.5f;

        // Measure word positions once via HitTestTextRange and draw each dropped word individually.
        int searchCursor = 0;
        for (int i = 0; i < words.Count; i++)
        {
            double sinceStart = frame.SongPositionSeconds - words[i].Time;
            if (sinceStart < -0.02)
                continue;

            string trimmed = words[i].Text.Trim();
            if (trimmed.Length == 0)
                continue;

            int pos = line.Text.IndexOf(trimmed, searchCursor, StringComparison.Ordinal);
            if (pos < 0)
                pos = line.Text.IndexOf(trimmed, searchCursor, StringComparison.OrdinalIgnoreCase);
            if (pos < 0)
                continue;

            searchCursor = pos + trimmed.Length;
            var regions = layout.HitTestTextRange((uint)pos, (uint)trimmed.Length, left, originY);
            if (regions.Length == 0)
                continue;

            float t = (float)Math.Clamp(sinceStart / 0.42, 0.0, 1.0);
            float dropY = DropOffset(t) * -76f;
            float alpha = Math.Clamp((float)(sinceStart / 0.12), 0f, 1f);
            bool isActive = i == frame.WordIndex;

            var baseCol = isActive ? RgbColor.Lerp(frame.Color0, RgbColor.White, 0.45f) : RgbColor.White;
            var region = regions[0];
            var wordRect = new Rect(region.Left - 8f, region.Top + dropY - 4f, region.Width + 16f, region.Height + 12f);

            using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.58f * alpha));
            using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(baseCol.Rf, baseCol.Gf, baseCol.Bf, alpha));

            ctx.Canvas.DrawText(trimmed, _format, new Rect(wordRect.X, wordRect.Y + 3f, wordRect.Width, wordRect.Height), shadow);
            ctx.Canvas.DrawText(trimmed, _format, wordRect, brush);
        }
    }

    // Damped spring easing: drops fast, overshoots slightly, settles cleanly at 0.
    private static float DropOffset(float t)
    {
        if (t >= 1f) return 0f;
        return MathF.Exp(-6.0f * t) * MathF.Cos(10.5f * t);
    }

    private void EnsureFormat(IDWriteFactory dwrite, float h)
    {
        if (_format is not null && Math.Abs(_lastHeight - h) < 2f)
            return;

        _format?.Dispose();
        _lastHeight = h;

        float size = Math.Clamp(h * 0.064f, 32f, 64f);
        _format = dwrite.CreateTextFormat("Segoe UI", null, FontWeight.Bold, FontStyle.Normal, FontStretch.Normal, size, "");
        _format.TextAlignment = TextAlignment.Center;
        _format.ParagraphAlignment = ParagraphAlignment.Near;
        _format.WordWrapping = WordWrapping.Wrap;
    }
}
