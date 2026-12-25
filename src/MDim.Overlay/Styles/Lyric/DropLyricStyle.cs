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
        float maxW = w * 0.78f;
        var (driftX, driftY) = TextMotionHelper.AmbientDrift(frame.SongPositionSeconds, frame.SongTempoFactor, frame.MotionIntensity);
        float cx = (frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f) + driftX;
        float left = cx - maxW * 0.5f;
        float baseY = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                      + frame.LyricVerticalPosition * (h * 0.34f) + driftY;

        string family = ctx.Fonts?.PickFamilyForText(line.Text, isDisplay: true) ?? BundledFonts.DisplayLatin;
        float baseSize = Math.Clamp(h * 0.082f, 42f, 84f) * Math.Clamp(frame.LyricSizeScale, 0.5f, 1.8f);
        float fitSize = TextMotionHelper.FitFontSize(ctx, line.Text, family, baseSize, maxW, maxLines: 2);
        using var activeFormat = ctx.Fonts is not null
            ? ctx.Fonts.CreateFormat(family, fitSize, FontWeight.SemiBold, TextAlignment.Center, ParagraphAlignment.Near, WordWrapping.Wrap)
            : _format;

        using var layout = ctx.DWrite.CreateTextLayout(line.Text, activeFormat, maxW, fitSize * 3.0f);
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
            float alpha = Math.Clamp((float)(sinceStart / 0.12), 0f, 1f) * Math.Clamp(frame.LyricOpacity, 0f, 1f);
            if (alpha <= 0.005f) continue;

            bool isActive = i == frame.WordIndex;
            var baseCol = isActive ? RgbColor.Lerp(frame.Color0, RgbColor.White, 0.45f) : RgbColor.White;
            var region = regions[0];
            var rawRect = new Rect(region.Left - 8f, region.Top + dropY - 4f, region.Width + 16f, region.Height + 12f);
            var (fx, fy, fs, ft) = TextMotionHelper.ApplyFisheye(rawRect.X + rawRect.Width * 0.5f, rawRect.Y + rawRect.Height * 0.5f, cx, baseY, Math.Max(maxW * 0.56f, 280f), frame.FisheyeIntensity);
            var wordRect = new Rect(fx - rawRect.Width * 0.5f, fy - rawRect.Height * 0.5f, rawRect.Width, rawRect.Height);

            using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.58f * alpha));
            using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(baseCol.Rf, baseCol.Gf, baseCol.Bf, alpha));

            var savedT = ctx.Canvas.Transform;
            if (Math.Abs(fs - 1f) > 0.001f || Math.Abs(ft) > 0.001f)
                ctx.Canvas.Transform = Matrix3x2.CreateRotation(ft, new Vector2(fx, fy)) * Matrix3x2.CreateScale(fs, fs, new Vector2(fx, fy)) * savedT;
            try
            {
                if (isActive && sinceStart < 0.25)
                {
                    float haloA = (float)(1.0 - sinceStart / 0.25) * 0.35f * alpha;
                    using var halo = ctx.Canvas.CreateSolidColorBrush(new Color4(frame.Color0.Rf, frame.Color0.Gf, frame.Color0.Bf, haloA));
                    ctx.Canvas.DrawText(trimmed, activeFormat, new Rect(wordRect.X - 2f, wordRect.Y, wordRect.Width, wordRect.Height), halo);
                    ctx.Canvas.DrawText(trimmed, activeFormat, new Rect(wordRect.X + 2f, wordRect.Y, wordRect.Width, wordRect.Height), halo);
                }

                ctx.Canvas.DrawText(trimmed, activeFormat, new Rect(wordRect.X, wordRect.Y + 3f, wordRect.Width, wordRect.Height), shadow);
                ctx.Canvas.DrawText(trimmed, activeFormat, wordRect, brush);
            }
            finally
            {
                ctx.Canvas.Transform = savedT;
            }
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
