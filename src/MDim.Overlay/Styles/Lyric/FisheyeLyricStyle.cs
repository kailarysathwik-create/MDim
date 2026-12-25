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
/// Wide-angle Fisheye lyric style with continuous timestamp-driven glide:
/// - Zero sudden highlight or scale jumps: every word glides smoothly along a curved lens arc.
/// - Focus position is interpolated directly from word timestamps so each word sits dead-center when sung.
/// - Magnification, colour highlight, glow, and opacity all follow smooth Gaussian curves of distance from center.
/// - Velocity is gently damped so pause, seek, and tempo changes never jerk.
/// </summary>
public sealed class FisheyeLyricStyle : ID2DLyricStyle
{
    public string Id => "fisheye";
    public string DisplayName => "Fisheye";
    public string Description => "Smooth wide-angle curved lens gliding continuously through each sung word.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;

    private int _lastLineIdx = int.MinValue;
    private double _lastSongTime = -999;
    private float _smoothFocusX;
    private float _focusVel;
    private bool _focusInitialized;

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
        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.05f);
        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                   + frame.LyricVerticalPosition * (h * 0.34f);

        float tempo = frame.SongTempoFactor > 0 ? frame.SongTempoFactor : TextMotionHelper.EstimateTempoFactor(current);
        var (driftX, driftY) = TextMotionHelper.AmbientDrift(frame.SongPositionSeconds, tempo, frame.MotionIntensity);
        var (_, enterAlpha, _) = TextMotionHelper.LineEnter(frame.SongPositionSeconds, current.Time, frame.MotionIntensity, tempo);
        float alpha = opacity * enterAlpha;
        if (alpha <= 0.005f)
            return;

        float lensCx = cx + driftX * 0.65f;
        float lensCy = cy + driftY * 0.65f;
        float lensR = Math.Clamp(Math.Min(w, h) * 0.42f, 220f, 440f);
        float bassPulse = TextMotionHelper.BassLineScale(frame.BassLevel, frame.MotionIntensity);

        DrawLensRings(ctx.Canvas, lensCx, lensCy, lensR * bassPulse, frame.Color0, frame.Color1, alpha);

        var words = current.Words is { Count: > 0 } wl
            ? wl
            : LyricsTimeline.WithEstimatedWords([current])[0].Words ?? [];
        if (words.Count == 0)
            return;

        float sizeScale = Math.Clamp(frame.LyricSizeScale, 0.5f, 1.8f);
        string family = ctx.Fonts?.PickFamilyForText(current.Text, isDisplay: true) ?? BundledFonts.DisplayLatin;
        float activeFontSize = Math.Clamp(h * 0.095f, 46f, 96f) * sizeScale;

        int prevIdx = FindNeighborNonEmpty(lines, frame.CurrentLineIndex - 1, -1);
        if (prevIdx >= 0)
            DrawCurvedCaption(ctx, lines[prevIdx].Text, lensCx, lensCy - lensR * 0.46f, w * 0.62f, activeFontSize * 0.30f, 0.24f * alpha);

        int nextIdx = FindNeighborNonEmpty(lines, frame.CurrentLineIndex + 1, +1);
        if (nextIdx >= 0)
            DrawCurvedCaption(ctx, lines[nextIdx].Text, lensCx, lensCy + lensR * 0.46f, w * 0.62f, activeFontSize * 0.28f, 0.20f * alpha);

        using var baseFmt = ctx.Fonts is not null
            ? ctx.Fonts.CreateFormat(family, activeFontSize, FontWeight.SemiBold, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.NoWrap)
            : ctx.DWrite.CreateTextFormat(family, null, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, activeFontSize, "");

        var widths = new float[words.Count];
        float gap = activeFontSize * 0.34f;
        for (int i = 0; i < words.Count; i++)
        {
            string txt = words[i].Text.Trim();
            if (txt.Length == 0) continue;
            using var lay = ctx.DWrite.CreateTextLayout(txt, baseFmt, 1200f, activeFontSize * 1.6f);
            widths[i] = lay.Metrics.WidthIncludingTrailingWhitespace;
        }

        // Compute horizontal centers for every word in line order.
        var centersX = new float[words.Count];
        centersX[0] = widths[0] * 0.5f;
        for (int i = 1; i < words.Count; i++)
            centersX[i] = centersX[i - 1] + widths[i - 1] * 0.5f + gap + widths[i] * 0.5f;

        // Compute continuous timestamp-driven target focus X so each word sits dead-center when sung!
        double songT = frame.SongPositionSeconds;
        float targetFocusX = ComputeContinuousFocusX(words, centersX, songT);

        bool lineChanged = frame.CurrentLineIndex != _lastLineIdx;
        bool jumped = Math.Abs(songT - _lastSongTime) > 0.65;
        _lastLineIdx = frame.CurrentLineIndex;
        _lastSongTime = songT;

        if (!_focusInitialized || lineChanged || jumped || !frame.IsPlaying)
        {
            _smoothFocusX = targetFocusX;
            _focusVel = 0f;
            _focusInitialized = true;
        }
        else
        {
            // Critically damped spring glide: fast parts track briskly, slow parts glide, zero jerks on tempo shift!
            const float stiffness = 42f;
            const float damping = 13f;
            float accel = stiffness * (targetFocusX - _smoothFocusX) - damping * _focusVel;
            _focusVel += accel * dt;
            _smoothFocusX += _focusVel * dt;
        }

        float normSpan = Math.Max(w * 0.34f, 250f);

        for (int i = 0; i < words.Count; i++)
        {
            string txt = words[i].Text.Trim();
            if (txt.Length == 0) continue;

            float relX = centersX[i] - _smoothFocusX;
            float rawX = lensCx + relX;
            float normDist = relX / normSpan;
            if (Math.Abs(normDist) > 1.45f)
                continue;

            // Pure continuous Gaussian lens focus curve — ZERO sudden highlight or scale jumps!
            float focusBell = MathF.Exp(-(normDist * normDist) / 0.14f); // 1.0 dead center -> smoothly 0.0 outward
            float pastFactor = relX < 0f ? Math.Clamp(-normDist * 1.1f, 0f, 1f) : 0f;

            var (fx, fy, fishScale, fishTilt) = TextMotionHelper.ApplyFisheye(rawX, lensCy, lensCx, lensCy, lensR * 1.18f, 0.88f);
            float arcDrop = normDist * normDist * lensR * 0.16f;
            float continuousScale = (0.74f + focusBell * 0.50f) * fishScale * bassPulse;
            float totalScale = Math.Clamp(continuousScale, 0.50f, 1.46f);
            float tilt = fishTilt + normDist * 0.12f;

            float distFade = Math.Clamp(1f - Math.Abs(normDist) * 0.58f, 0.16f, 1f);
            float wordAlpha = (0.42f + focusBell * 0.58f + pastFactor * 0.12f) * distFade * alpha;
            wordAlpha = Math.Clamp(wordAlpha, 0f, 1f);

            // Smooth colour cross-fade: upcoming white -> center album palette highlight -> sung soft secondary.
            var restingCol = RgbColor.Lerp(RgbColor.White, RgbColor.Lerp(frame.Color1, RgbColor.White, 0.62f), pastFactor);
            var peakCol = RgbColor.Lerp(frame.Color0, RgbColor.White, 0.44f);
            var col = RgbColor.Lerp(restingCol, peakCol, focusBell);

            var center = new Vector2(fx, fy + arcDrop);
            float boxW = Math.Max(80f, widths[i] + 44f);
            float boxH = activeFontSize * 1.65f;
            var rect = new Rect(center.X - boxW * 0.5f, center.Y - boxH * 0.5f, boxW, boxH);

            var saved = ctx.Canvas.Transform;
            ctx.Canvas.Transform =
                Matrix3x2.CreateRotation(tilt, center) *
                Matrix3x2.CreateScale(totalScale, totalScale, center) *
                saved;
            try
            {
                using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.68f * wordAlpha));
                ctx.Canvas.DrawText(txt, baseFmt, new Rect(rect.X, rect.Y + 3.5f, rect.Width, rect.Height), shadow);

                if (focusBell > 0.08f)
                {
                    using var halo = ctx.Canvas.CreateSolidColorBrush(new Color4(frame.Color0.Rf, frame.Color0.Gf, frame.Color0.Bf, 0.36f * focusBell * alpha));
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

    private static float ComputeContinuousFocusX(IReadOnlyList<LyricWord> words, float[] centersX, double songT)
    {
        if (words.Count == 1)
            return centersX[0];

        if (songT <= words[0].Time)
            return centersX[0];

        for (int i = 0; i < words.Count - 1; i++)
        {
            double t0 = words[i].Time;
            double t1 = words[i + 1].Time;
            if (songT <= t1)
            {
                double span = Math.Max(0.06, t1 - t0);
                float u = (float)Math.Clamp((songT - t0) / span, 0.0, 1.0);
                // Smoothstep ease so words linger gently through the lens apex and glide cleanly to the next!
                float eased = u * u * (3f - 2f * u);
                return centersX[i] + (centersX[i + 1] - centersX[i]) * eased;
            }
        }

        return centersX[^1];
    }

    private static void DrawLensRings(ID2D1DeviceContext canvas, float cx, float cy, float r, RgbColor c0, RgbColor c1, float alpha)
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
