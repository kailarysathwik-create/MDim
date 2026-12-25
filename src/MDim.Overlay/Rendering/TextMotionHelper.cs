using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;

namespace MDim.Overlay.Rendering;

/// <summary>
/// Pure song-time-driven motion curves shared across lyric styles.
/// Strictly derived from song position so pause, seek, and offset changes respond instantly.
/// </summary>
public static class TextMotionHelper
{
    public static float IntensityScale(MotionIntensity mode) => mode switch
    {
        MotionIntensity.Off => 0f,
        MotionIntensity.Lively => 1.30f,
        _ => 1.0f // Calm default
    };

    /// <summary>
    /// Line enter animation: rise 24px, fade 0..1, unblur strength 1..0 over ~350ms (tempo-scaled).
    /// </summary>
    public static (float OffsetY, float Alpha, float BlurAmount) LineEnter(
        double songTime,
        double lineStart,
        MotionIntensity mode,
        float tempoFactor = 1f)
    {
        float k = IntensityScale(mode);
        if (k <= 0f)
            return (0f, 1f, 0f);

        double dur = Math.Clamp(0.35 / Math.Clamp(tempoFactor, 0.65f, 1.5f), 0.22, 0.52);
        float t = (float)Math.Clamp((songTime - lineStart) / dur, 0.0, 1.0);
        float ease = 1f - MathF.Pow(1f - t, 3f);

        float offsetY = (1f - ease) * 24f * k;
        float alpha = ease;
        float blur = (1f - ease) * k;
        return (offsetY, alpha, blur);
    }

    /// <summary>
    /// Line exit into previous-line spot: drift up, shrink to 85%, fade cleanly.
    /// </summary>
    public static (float OffsetY, float Scale, float Alpha) LineExit(
        double songTime,
        double exitStart,
        MotionIntensity mode,
        float tempoFactor = 1f)
    {
        float k = IntensityScale(mode);
        if (k <= 0f)
            return (-62f, 0.85f, 0.30f);

        double dur = Math.Clamp(0.42 / Math.Clamp(tempoFactor, 0.65f, 1.5f), 0.26, 0.60);
        float t = (float)Math.Clamp((songTime - exitStart) / dur, 0.0, 1.0);
        float ease = 1f - MathF.Pow(1f - t, 3f);

        float offsetY = -ease * 64f;
        float scale = 1f - ease * 0.15f; // shrinks smoothly to 85%
        float alpha = Math.Clamp(0.95f - ease * 0.63f, 0.30f, 0.95f);
        return (offsetY, scale, alpha);
    }

    /// <summary>
    /// Active word spring pop: scales smoothly up to 1.08 with a soft spring, then settles at 1.0.
    /// </summary>
    public static float ActiveWordScale(double songTime, double wordStart, MotionIntensity mode)
    {
        float k = IntensityScale(mode);
        if (k <= 0f)
            return 1f;

        double dt = songTime - wordStart;
        if (dt < 0 || dt > 0.55)
            return 1f;

        float t = (float)dt;
        float bump = MathF.Sin(Math.Clamp(t / 0.16f, 0f, 1f) * MathF.PI * 0.5f) *
                     MathF.Exp(-6.2f * Math.Max(0f, t - 0.06f));
        return 1f + Math.Min(0.08f, 0.08f * bump * k);
    }

    /// <summary>
    /// Bass hit pulse on whole line: strictly capped at 3% scale (1.00 .. 1.03).
    /// </summary>
    public static float BassLineScale(float bassLevel, MotionIntensity mode)
    {
        float k = IntensityScale(mode);
        if (k <= 0f)
            return 1f;

        return 1f + Math.Clamp(bassLevel * 0.03f * k, 0f, 0.03f);
    }

    /// <summary>
    /// Subtle wide-angle fisheye lens projection centered on (cx, cy).
    /// Center characters/words bulge gently forward; outer ones curve slightly inward.
    /// Zero offscreen allocation — runs natively inside each style's draw loop.
    /// </summary>
    public static (float X, float Y, float Scale, float TiltRad) ApplyFisheye(
        float x,
        float y,
        float cx,
        float cy,
        float maxR,
        float strength)
    {
        float s = Math.Clamp(strength, 0f, 1.0f);
        if (s <= 0.005f || maxR < 1f)
            return (x, y, 1f, 0f);

        float rx = x - cx;
        float ry = y - cy;
        float nx = rx / maxR;
        float ny = ry / maxR;
        float r2 = Math.Clamp(nx * nx + ny * ny, 0f, 1.5f);

        // Barrel/fisheye radial mapping: slight expansion near center, gentle pinch toward edges.
        float warp = 1f + s * (0.20f - 0.19f * r2);
        float scale = 1f + s * (0.26f * Math.Max(0f, 1f - r2 * 0.9f) - 0.12f * r2);
        float curveY = -MathF.Sign(ny) * (nx * nx) * s * 14f * Math.Clamp(Math.Abs(ny) + 0.35f, 0f, 1f);
        float tilt = nx * ny * s * 0.10f;
        return (cx + rx * warp, cy + ry * warp + curveY, Math.Clamp(scale, 0.72f, 1.38f), tilt);
    }

    /// <summary>
    /// Computes 3 flat hard-edged cel-shading tones (highlight, base, shade) from the album palette,
    /// plus a deep ink outline and thin light outer rim so words read cleanly on dark wallpapers.
    /// </summary>
    public static (RgbColor Highlight, RgbColor Base, RgbColor Shade, RgbColor Ink, RgbColor Rim) ComputeCelTones(
        RgbColor c0,
        RgbColor c1)
    {
        var highlight = RgbColor.Lerp(c0, RgbColor.White, 0.72f);
        var baseTone = c0;
        var darkMix = RgbColor.Lerp(c0, c1, 0.48f);
        var shade = new RgbColor(
            (byte)Math.Clamp((int)(darkMix.R * 0.56f), 0, 255),
            (byte)Math.Clamp((int)(darkMix.G * 0.56f), 0, 255),
            (byte)Math.Clamp((int)(darkMix.B * 0.56f), 0, 255));
        var ink = new RgbColor(12, 9, 18);
        var rim = new RgbColor(246, 240, 255);
        return (highlight, baseTone, shade, ink, rim);
    }

    /// <summary>
    /// Crisp comic/cel squash-and-stretch curve on snap-in (progress 0..1 over ~220ms).
    /// </summary>
    public static (float ScaleX, float ScaleY) CelSquashStretch(float snapT)
    {
        if (snapT <= 0f) return (0.76f, 1.24f);
        if (snapT >= 1f) return (1f, 1f);

        // Quick wide squash -> tiny tall rebound -> settle at (1, 1).
        float damp = MathF.Exp(-5.5f * snapT);
        float wave = MathF.Cos(snapT * MathF.PI * 2.4f);
        float sx = 1f + 0.16f * damp * wave;
        float sy = 1f - 0.14f * damp * wave;
        return (Math.Clamp(sx, 0.85f, 1.22f), Math.Clamp(sy, 0.82f, 1.18f));
    }

    /// <summary>
    /// Gentle continuous Lissajous drift driven purely by song time so pause/seek stay exact.
    /// Keeps lyrics feeling weightless and alive without sacrificing readability.
    /// </summary>
    public static (float X, float Y) AmbientDrift(double songTime, float tempoFactor, MotionIntensity mode)
    {
        float k = IntensityScale(mode);
        if (k <= 0f)
            return (0f, 0f);

        double speed = Math.Clamp(tempoFactor, 0.72f, 1.35f);
        float t = (float)(songTime * speed);
        float ampX = 7.5f * k;
        float ampY = 5.0f * k;
        return (MathF.Sin(t * 0.58f) * ampX + MathF.Sin(t * 0.27f) * ampX * 0.35f,
                MathF.Cos(t * 0.43f) * ampY + MathF.Sin(t * 0.89f) * ampY * 0.25f);
    }

    /// <summary>
    /// Long held note breathing glow (0.85..1.18) and gentle vertical float (+/- 4px).
    /// </summary>
    public static (float GlowMult, float FloatY) HeldBreath(double songTime, float holdAge, MotionIntensity mode)
    {
        float k = IntensityScale(mode);
        if (k <= 0f || holdAge <= 0f)
            return (1f, 0f);

        float blend = Math.Clamp(holdAge / 0.35f, 0f, 1f);
        float glow = 1f + MathF.Sin((float)songTime * 2.8f) * 0.16f * blend * k;
        float floatY = MathF.Sin((float)songTime * 2.1f) * 3.8f * blend * k;
        return (glow, floatY);
    }

    /// <summary>
    /// Estimates a song tempo multiplier (0.7 slow .. 1.35 fast) from the active line's word pace.
    /// </summary>
    public static float EstimateTempoFactor(LyricLine? line)
    {
        if (line?.Words is not { Count: >= 2 } words)
            return 1f;

        double dur = Math.Max(0.4, (line.EndTime ?? (words[^1].Time + 0.5)) - words[0].Time);
        double wps = words.Count / dur; // words per second
        return (float)Math.Clamp(wps / 2.4, 0.72, 1.35);
    }

    public static float FitFontSize(in D2DRenderContext ctx, string text, string family, float startSize, float maxW, int maxLines)
    {
        float size = startSize;
        while (size > 22f)
        {
            using var fmt = ctx.Fonts is not null
                ? ctx.Fonts.CreateFormat(family, size, Vortice.DirectWrite.FontWeight.SemiBold, Vortice.DirectWrite.TextAlignment.Center, Vortice.DirectWrite.ParagraphAlignment.Near, Vortice.DirectWrite.WordWrapping.Wrap)
                : ctx.DWrite.CreateTextFormat(family, null, Vortice.DirectWrite.FontWeight.SemiBold, Vortice.DirectWrite.FontStyle.Normal, Vortice.DirectWrite.FontStretch.Normal, size, "");
            using var layout = ctx.DWrite.CreateTextLayout(text, fmt, maxW, 500f);
            if (layout.Metrics.LineCount <= maxLines && layout.Metrics.Width <= maxW + 2f)
                return size;
            size -= 3f;
        }
        return size;
    }
}
