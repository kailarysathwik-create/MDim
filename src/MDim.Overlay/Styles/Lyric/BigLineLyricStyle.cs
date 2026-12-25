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
/// Large centered lyric line using bundled OFL fonts (Sora / Ramabhadra / Kalam).
/// Centered on monitor work area (max 70% width, max 2 balanced lines, auto-sized to fit)
/// with smooth word-by-word palette fill, enter/exit motion, spring word pop, and soft shadow.
/// </summary>
public sealed class BigLineLyricStyle : ID2DLyricStyle
{
    public string Id => "big-line";
    public string DisplayName => "Big Line";
    public string Description => "Centered Sora / Ramabhadra / Kalam line filling word by word with palette glow.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        if (frame.Lines is not { Count: > 0 } lines)
            return;

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                   + frame.LyricVerticalPosition * (h * 0.34f);

        float maxW = w * 0.78f;
        float left = cx - maxW * 0.5f;
        float sizeScale = Math.Clamp(frame.LyricSizeScale, 0.5f, 1.8f);
        float punchBoost = frame.CurrentLine is not null && frame.CurrentLine.Text.Length is > 0 and <= 18 ? 1.20f : 1.0f;
        float baseSize = Math.Clamp(h * 0.090f, 44f, 94f) * sizeScale * punchBoost;

        int lineIdx = frame.CurrentLineIndex;
        var current = frame.CurrentLine;
        float tempo = frame.SongTempoFactor > 0 ? frame.SongTempoFactor : TextMotionHelper.EstimateTempoFactor(current);

        if (current is null)
            return;

        if (string.IsNullOrWhiteSpace(current.Text))
        {
            DrawInstrumentalDots(ctx.Canvas, cx, cy, frame.Color0, frame.Color1, frame.ElapsedSeconds);
            return;
        }

        var (driftX, driftY) = TextMotionHelper.AmbientDrift(frame.SongPositionSeconds, tempo, frame.MotionIntensity);
        var (enterY, enterAlpha, enterBlur) = TextMotionHelper.LineEnter(frame.SongPositionSeconds, current.Time, frame.MotionIntensity, tempo);
        enterAlpha *= Math.Clamp(frame.LyricOpacity, 0f, 1f);
        if (enterAlpha <= 0.005f) return;
        float bassScale = TextMotionHelper.BassLineScale(frame.BassLevel, frame.MotionIntensity);
        float holdAge = current.EndTime.HasValue ? (float)Math.Max(0.0, frame.SongPositionSeconds - current.EndTime.Value) : 0f;
        var (breathGlow, floatY) = TextMotionHelper.HeldBreath(frame.SongPositionSeconds, holdAge, frame.MotionIntensity);

        string family = ctx.Fonts?.PickFamilyForText(current.Text, isDisplay: true) ?? BundledFonts.DisplayLatin;
        float mainSize = TextMotionHelper.FitFontSize(ctx, current.Text, family, baseSize, maxW, maxLines: 2);

        using var format = ctx.Fonts is not null
            ? ctx.Fonts.CreateFormat(family, mainSize, FontWeight.SemiBold, TextAlignment.Center, ParagraphAlignment.Near, WordWrapping.Wrap)
            : ctx.DWrite.CreateTextFormat(family, null, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, mainSize, "");

        string displayText = BalanceTwoLines(ctx, current.Text, format, maxW);
        using var layout = ctx.DWrite.CreateTextLayout(displayText, format, maxW, mainSize * 3.0f);
        var metrics = layout.Metrics;
        var drawOrigin = new Vector2(left + driftX, cy - metrics.Height * 0.5f + enterY + floatY + driftY);

        // Previous line above (small & faint) measured against real active line height
        int prevIdx = FindNeighborNonEmpty(lines, lineIdx - 1, -1);
        if (prevIdx >= 0)
        {
            var prev = lines[prevIdx];
            double exitStart = current.Time;
            var (exY, exScale, exAlpha) = TextMotionHelper.LineExit(frame.SongPositionSeconds, exitStart, frame.MotionIntensity, tempo);
            float capGap = Math.Max(42f, mainSize * 0.62f);
            DrawCaption(ctx, prev.Text, left + driftX * 0.45f, cy - metrics.Height * 0.5f - capGap + (exY + 64f) * 0.25f + driftY * 0.45f, maxW, baseSize * 0.38f * exScale, exAlpha * 0.85f);
        }

        // Next line below (fainter) with generous vertical clearance
        int nextIdx = FindNeighborNonEmpty(lines, lineIdx + 1, +1);
        if (nextIdx >= 0)
        {
            float capGap = Math.Max(42f, mainSize * 0.62f);
            DrawCaption(ctx, lines[nextIdx].Text, left - driftX * 0.35f, cy + metrics.Height * 0.5f + capGap + driftY * 0.35f, maxW, baseSize * 0.36f, 0.26f);
        }

        var savedT = ctx.Canvas.Transform;
        ctx.Canvas.Transform = Matrix3x2.CreateScale(bassScale, bassScale, new Vector2(cx + driftX, cy + enterY + floatY + driftY)) * savedT;

        try
        {
            // Soft shadow for readability on any wallpaper
            using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.58f * enterAlpha));
            ctx.Canvas.DrawTextLayout(drawOrigin + new Vector2(0f, 3f), layout, shadow, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(drawOrigin + new Vector2(2f, 2f), layout, shadow, DrawTextOptions.None);

            // Base unsung layer
            using var dim = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.28f * enterAlpha));
            ctx.Canvas.DrawTextLayout(drawOrigin, layout, dim, DrawTextOptions.None);

            // Word-by-word palette fill + spring pop on active word + subtle fisheye lens curve
            var words = current.Words;
            if (words is { Count: > 0 } && frame.WordIndex >= 0)
            {
                DrawWordFill(ctx.Canvas, layout, drawOrigin, displayText, words, frame.WordIndex, frame.WordProgress,
                    frame.Color0, frame.Color1, enterAlpha, enterBlur, breathGlow, frame.SongPositionSeconds, frame.MotionIntensity,
                    cx + driftX, cy + enterY + floatY + driftY, Math.Max(maxW * 0.56f, 280f), frame.FisheyeIntensity);
            }
        }
        finally
        {
            ctx.Canvas.Transform = savedT;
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
        float alpha,
        float blurAmount,
        float breathGlow,
        double songTime,
        MotionIntensity motion,
        float fishCx,
        float fishCy,
        float fishR,
        float fishK)
    {
        var hitColor = RgbColor.Lerp(c0, RgbColor.White, 0.45f);
        using var sungBrush = canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.96f * alpha));
        using var glowBrush = canvas.CreateSolidColorBrush(new Color4(c0.Rf, c0.Gf, c0.Bf, Math.Clamp(0.42f * alpha * breathGlow, 0f, 1f)));
        using var activeBrush = canvas.CreateSolidColorBrush(new Color4(hitColor.Rf, hitColor.Gf, hitColor.Bf, alpha));

        int searchCursor = 0;
        for (int i = 0; i < words.Count && i <= activeWordIdx; i++)
        {
            string trimmed = words[i].Text.Trim();
            if (trimmed.Length == 0)
                continue;

            int pos = lineText.IndexOf(trimmed, searchCursor, StringComparison.Ordinal);
            if (pos < 0)
                continue;

            searchCursor = pos + trimmed.Length;
            var regions = layout.HitTestTextRange((uint)pos, (uint)trimmed.Length, origin.X, origin.Y);
            bool isActive = i == activeWordIdx;
            float fillFraction = isActive ? Math.Clamp(wordProgress, 0.08f, 1f) : 1f;
            float wScale = isActive ? TextMotionHelper.ActiveWordScale(songTime, words[i].Time, motion) : 1f;

            foreach (var r in regions)
            {
                var center = new Vector2(r.Left + r.Width * 0.5f, r.Top + r.Height * 0.5f);
                var (_, _, fishScale, fishTilt) = TextMotionHelper.ApplyFisheye(center.X, center.Y, fishCx, fishCy, fishR, fishK);
                float totalScale = wScale * fishScale;
                var saved = canvas.Transform;
                if (Math.Abs(totalScale - 1f) > 0.001f || Math.Abs(fishTilt) > 0.001f)
                    canvas.Transform = Matrix3x2.CreateRotation(fishTilt, center) *
                                       Matrix3x2.CreateScale(totalScale, totalScale, center) * saved;

                try
                {
                    var clipRect = new Rect(r.Left - 3f, r.Top - 8f, r.Width * fillFraction + 6f, r.Height + 16f);
                    canvas.PushAxisAlignedClip(clipRect, AntialiasMode.PerPrimitive);

                    if (isActive)
                    {
                        float o = 1.6f + blurAmount * 2.5f;
                        canvas.DrawTextLayout(origin + new Vector2(-o, 0), layout, glowBrush, DrawTextOptions.None);
                        canvas.DrawTextLayout(origin + new Vector2(o, 0), layout, glowBrush, DrawTextOptions.None);
                        canvas.DrawTextLayout(origin + new Vector2(0, -o * 0.6f), layout, glowBrush, DrawTextOptions.None);
                        canvas.DrawTextLayout(origin, layout, activeBrush, DrawTextOptions.None);

                        // Subtle progress underline beneath the active word
                        float uy = r.Top + r.Height + 2f;
                        canvas.DrawLine(new Vector2(r.Left, uy), new Vector2(r.Left + r.Width * fillFraction, uy), activeBrush, 2.4f);
                    }
                    else
                    {
                        canvas.DrawTextLayout(origin, layout, sungBrush, DrawTextOptions.None);
                    }

                    canvas.PopAxisAlignedClip();
                }
                finally
                {
                    canvas.Transform = saved;
                }
            }
        }
    }

    private static void DrawCaption(in D2DRenderContext ctx, string text, float left, float centerY, float maxW, float size, float alpha)
    {
        if (string.IsNullOrWhiteSpace(text) || alpha <= 0.01f)
            return;

        string family = ctx.Fonts?.PickFamilyForText(text, isDisplay: false) ?? BundledFonts.DisplayLatin;
        using var fmt = ctx.Fonts is not null
            ? ctx.Fonts.CreateFormat(family, Math.Max(14f, size), FontWeight.Normal, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.Wrap)
            : ctx.DWrite.CreateTextFormat(family, null, FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, Math.Max(14f, size), "");

        var rect = new Rect(left, centerY - size * 1.1f, maxW, size * 2.2f);
        using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.45f * alpha));
        using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, alpha));
        ctx.Canvas.DrawText(text, fmt, new Rect(rect.X, rect.Y + 2f, rect.Width, rect.Height), shadow);
        ctx.Canvas.DrawText(text, fmt, rect, brush);
    }

    private static void DrawInstrumentalDots(ID2D1DeviceContext canvas, float cx, float cy, RgbColor c0, RgbColor c1, double time)
    {
        for (int i = 0; i < 3; i++)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin((float)(time * 3.0 - i * 0.55));
            var col = RgbColor.Lerp(c0, c1, i * 0.5f);
            using var brush = canvas.CreateSolidColorBrush(new Color4(col.Rf, col.Gf, col.Bf, 0.35f + pulse * 0.6f));
            canvas.FillEllipse(new Ellipse(new Vector2(cx + (i - 1) * 26f, cy - pulse * 5f), 5f + pulse * 2f, 5f + pulse * 2f), brush);
        }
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

    private static string BalanceTwoLines(in D2DRenderContext ctx, string text, IDWriteTextFormat fmt, float maxW)
    {
        using var check = ctx.DWrite.CreateTextLayout(text, fmt, maxW, 500f);
        if (check.Metrics.LineCount <= 1)
            return text;

        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4)
            return text;

        int mid = text.Length / 2;
        int bestSpace = -1;
        int bestDist = int.MaxValue;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == ' ')
            {
                int d = Math.Abs(i - mid);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestSpace = i;
                }
            }
        }

        return bestSpace > 0 ? text[..bestSpace] + "\n" + text[(bestSpace + 1)..] : text;
    }
}
