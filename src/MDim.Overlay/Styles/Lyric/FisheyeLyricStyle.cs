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
/// Standalone wide-angle Fisheye lens lyric style.
/// Words curve along a smooth convex barrel lens: the active center word magnifies boldly forward,
/// surrounding words tilt and curve inward toward the edges, accented by faint concentric lens rings.
/// </summary>
public sealed class FisheyeLyricStyle : ID2DLyricStyle
{
    public string Id => "fisheye";
    public string DisplayName => "Fisheye";
    public string Description => "Wide-angle curved lens view magnifying the active word with curved outer depth.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        if (frame.Lines is not { Count: > 0 } lines || frame.CurrentLine is not { } current)
            return;

        if (string.IsNullOrWhiteSpace(current.Text))
            return;

        float opacity = Math.Clamp(frame.LyricOpacity, 0f, 1f);
        if (opacity <= 0.005f)
            return;

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                   + frame.LyricVerticalPosition * (h * 0.34f);

        float tempo = frame.SongTempoFactor > 0 ? frame.SongTempoFactor : TextMotionHelper.EstimateTempoFactor(current);
        var (driftX, driftY) = TextMotionHelper.AmbientDrift(frame.SongPositionSeconds, tempo, frame.MotionIntensity);
        var (_, enterAlpha, _) = TextMotionHelper.LineEnter(frame.SongPositionSeconds, current.Time, frame.MotionIntensity, tempo);
        float alpha = opacity * enterAlpha;
        if (alpha <= 0.005f)
            return;

        float lensCx = cx + driftX * 0.7f;
        float lensCy = cy + driftY * 0.7f;
        float lensR = Math.Clamp(Math.Min(w, h) * 0.42f, 220f, 440f);
        float bassPulse = TextMotionHelper.BassLineScale(frame.BassLevel, frame.MotionIntensity);

        // Subtle curved glass lens rings behind the lyrics.
        DrawLensRings(ctx.Canvas, lensCx, lensCy, lensR * bassPulse, frame.Color0, frame.Color1, alpha);

        var words = current.Words is { Count: > 0 } wl
            ? wl
            : LyricsTimeline.WithEstimatedWords([current])[0].Words ?? [];
        if (words.Count == 0)
            return;

        int activeIdx = Math.Clamp(frame.WordIndex < 0 ? 0 : frame.WordIndex, 0, words.Count - 1);
        float sizeScale = Math.Clamp(frame.LyricSizeScale, 0.5f, 1.8f);
        string family = ctx.Fonts?.PickFamilyForText(current.Text, isDisplay: true) ?? BundledFonts.DisplayLatin;
        float activeFontSize = Math.Clamp(h * 0.095f, 46f, 96f) * sizeScale;

        // Previous line faint high on top curve of the lens.
        int prevIdx = FindNeighborNonEmpty(lines, frame.CurrentLineIndex - 1, -1);
        if (prevIdx >= 0)
            DrawCurvedCaption(ctx, lines[prevIdx].Text, lensCx, lensCy - lensR * 0.46f, w * 0.62f, activeFontSize * 0.30f, 0.24f * alpha);

        // Next line faint low on bottom curve of the lens.
        int nextIdx = FindNeighborNonEmpty(lines, frame.CurrentLineIndex + 1, +1);
        if (nextIdx >= 0)
            DrawCurvedCaption(ctx, lines[nextIdx].Text, lensCx, lensCy + lensR * 0.46f, w * 0.62f, activeFontSize * 0.28f, 0.20f * alpha);

        // Measure every word horizontally centered around the active word so the active word sits right at the lens apex!
        var widths = new float[words.Count];
        float gap = activeFontSize * 0.30f;

        using var baseFmt = ctx.Fonts is not null
            ? ctx.Fonts.CreateFormat(family, activeFontSize, FontWeight.SemiBold, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.NoWrap)
            : ctx.DWrite.CreateTextFormat(family, null, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, activeFontSize, "");

        for (int i = 0; i < words.Count; i++)
        {
            string txt = words[i].Text.Trim();
            if (txt.Length == 0) continue;
            using var lay = ctx.DWrite.CreateTextLayout(txt, baseFmt, 1200f, activeFontSize * 1.6f);
            widths[i] = lay.Metrics.WidthIncludingTrailingWhitespace;
        }

        float smoothActive = activeIdx + Math.Clamp(frame.WordProgress, 0f, 1f) * 0.15f;
        float[] centersX = new float[words.Count];
        centersX[0] = widths[0] * 0.5f;
        for (int i = 1; i < words.Count; i++)
            centersX[i] = centersX[i - 1] + widths[i - 1] * 0.5f + gap + widths[i] * 0.5f;

        int lo = Math.Clamp((int)MathF.Floor(smoothActive), 0, words.Count - 1);
        int hi = Math.Min(words.Count - 1, lo + 1);
        float frac = smoothActive - lo;
        float focusX = centersX[lo] + (centersX[hi] - centersX[lo]) * frac;

        for (int i = 0; i < words.Count; i++)
        {
            string txt = words[i].Text.Trim();
            if (txt.Length == 0) continue;

            float rawX = lensCx + (centersX[i] - focusX);
            float normDist = (rawX - lensCx) / Math.Max(w * 0.36f, 260f);
            if (Math.Abs(normDist) > 1.38f)
                continue;

            // Pronounced fisheye arc: center word swells boldly, outer words dip slightly into a convex curve & shrink.
            var (fx, fy, fishScale, fishTilt) = TextMotionHelper.ApplyFisheye(rawX, lensCy, lensCx, lensCy, lensR * 1.15f, 0.92f);
            float arcDrop = normDist * normDist * lensR * 0.18f;
            bool isActive = i == activeIdx;
            float distFade = Math.Clamp(1f - Math.Abs(normDist) * 0.58f, 0.16f, 1f);
            float spring = isActive ? TextMotionHelper.ActiveWordScale(frame.SongPositionSeconds, words[i].Time, frame.MotionIntensity) : 1f;
            float totalScale = Math.Clamp(fishScale * spring * (isActive ? 1.18f : 0.78f), 0.48f, 1.48f) * bassPulse;
            float tilt = fishTilt + normDist * 0.14f;

            var center = new Vector2(fx, fy + arcDrop);
            float boxW = Math.Max(80f, widths[i] + 40f);
            float boxH = activeFontSize * 1.65f;
            var rect = new Rect(center.X - boxW * 0.5f, center.Y - boxH * 0.5f, boxW, boxH);

            var col = isActive
                ? RgbColor.Lerp(frame.Color0, RgbColor.White, 0.48f)
                : (i < activeIdx ? RgbColor.Lerp(frame.Color1, RgbColor.White, 0.65f) : RgbColor.White);
            float wordAlpha = (isActive ? 1f : (i < activeIdx ? 0.74f : 0.44f)) * distFade * alpha;

            var saved = ctx.Canvas.Transform;
            ctx.Canvas.Transform =
                Matrix3x2.CreateRotation(tilt, center) *
                Matrix3x2.CreateScale(totalScale, totalScale, center) *
                saved;
            try
            {
                using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.68f * wordAlpha));
                ctx.Canvas.DrawText(txt, baseFmt, new Rect(rect.X, rect.Y + 3.5f, rect.Width, rect.Height), shadow);

                if (isActive)
                {
                    using var halo = ctx.Canvas.CreateSolidColorBrush(new Color4(frame.Color0.Rf, frame.Color0.Gf, frame.Color0.Bf, 0.34f * wordAlpha));
                    ctx.Canvas.DrawText(txt, baseFmt, new Rect(rect.X - 3f, rect.Y, rect.Width, rect.Height), halo);
                    ctx.Canvas.DrawText(txt, baseFmt, new Rect(rect.X + 3f, rect.Y, rect.Width, rect.Height), halo);
                }

                using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(col.Rf, col.Gf, col.Bf, wordAlpha));
                ctx.Canvas.DrawText(txt, baseFmt, rect, brush);
            }
            finally
            {
                ctx.Canvas.Transform = saved;
            }
        }
    }

    private static void DrawLensRings(
        ID2D1DeviceContext canvas,
        float cx,
        float cy,
        float r,
        RgbColor c0,
        RgbColor c1,
        float alpha)
    {
        using var outer = canvas.CreateSolidColorBrush(new Color4(c0.Rf, c0.Gf, c0.Bf, 0.14f * alpha));
        using var inner = canvas.CreateSolidColorBrush(new Color4(c1.Rf, c1.Gf, c1.Bf, 0.10f * alpha));
        canvas.DrawEllipse(new Ellipse(new Vector2(cx, cy), r * 1.18f, r * 0.72f), outer, 1.5f);
        canvas.DrawEllipse(new Ellipse(new Vector2(cx, cy), r * 0.84f, r * 0.50f), inner, 1.1f);
    }

    private static void DrawCurvedCaption(in D2DRenderContext ctx, string text, float cx, float cy, float maxW, float size, float alpha)
    {
        if (string.IsNullOrWhiteSpace(text) || alpha <= 0.01f)
            return;

        string fam = ctx.Fonts?.PickFamilyForText(text, isDisplay: false) ?? BundledFonts.DisplayLatin;
        using var fmt = ctx.Fonts is not null
            ? ctx.Fonts.CreateFormat(fam, Math.Max(14f, size), FontWeight.Normal, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.Wrap)
            : ctx.DWrite.CreateTextFormat(fam, null, FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, Math.Max(14f, size), "");
        var rect = new Rect(cx - maxW * 0.5f, cy - size * 1.2f, maxW, size * 2.4f);
        using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.5f * alpha));
        using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, alpha));
        ctx.Canvas.DrawText(text, fmt, new Rect(rect.X, rect.Y + 2f, rect.Width, rect.Height), shadow);
        ctx.Canvas.DrawText(text, fmt, rect, brush);
    }

    private static int FindNeighborNonEmpty(IReadOnlyList<LyricLine> lines, int start, int dir)
    {
        for (int i = start; i >= 0 && i < lines.Count; i += dir)
        {
            if (!string.IsNullOrWhiteSpace(lines[i].Text))
                return i;
        }
        return -1;
    }
}
