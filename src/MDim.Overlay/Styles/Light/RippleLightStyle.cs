using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Light;

/// <summary>
/// Each detected beat spawns a glowing wave that travels symmetrically from bottom center
/// along both sides up toward top center.
/// </summary>
public sealed class RippleLightStyle : ID2DLightStyle
{
    public string Id => "ripple";
    public string DisplayName => "Ripple";
    public string Description => "Each beat sends a glowing wave from bottom center up both sides.";
    public bool IsAnimated => true;

    private readonly record struct Wave(float Progress, RgbColor Color, float Strength);
    private readonly List<Wave> _waves = new(12);
    private int _colorCycle;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        if (w <= 2f || h <= 2f)
            return;

        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.1f);
        float speed = Math.Clamp(frame.Speed, 0.1f, 4f);
        float power = Math.Clamp(frame.Brightness, 0f, 1.5f);
        if (power <= 0.001f)
            return;

        if (frame.BeatTriggered)
        {
            var col = (_colorCycle++ % 3) switch
            {
                0 => frame.Color0,
                1 => frame.Color1,
                _ => frame.Color2
            };
            if (_waves.Count >= 10)
                _waves.RemoveAt(0);
            _waves.Add(new Wave(0f, col, Math.Clamp(0.75f + frame.BassLevel * 0.4f, 0.7f, 1.2f)));
        }

        // Advance active waves.
        for (int i = _waves.Count - 1; i >= 0; i--)
        {
            float next = _waves[i].Progress + dt * 0.92f * speed;
            if (next >= 1.15f)
                _waves.RemoveAt(i);
            else
                _waves[i] = _waves[i] with { Progress = next };
        }

        // Subtle ambient baseline around the edges so screen stays alive between beats.
        float baseDepth = Math.Clamp(frame.Thickness, 8f, 160f) * (0.45f + frame.BassLevel * 0.25f);
        float baseAlpha = 0.18f * power;
        DrawBaseRim(ctx.Canvas, w, h, baseDepth, baseAlpha, frame.Color0);

        float halfPerimeter = (w * 0.5f) + h + (w * 0.5f);
        float waveDepth = Math.Clamp(frame.Thickness, 10f, 160f) * 1.45f;
        float sigma = halfPerimeter * 0.085f;

        foreach (var wave in _waves)
        {
            float fade = Math.Clamp(1f - wave.Progress / 1.15f, 0f, 1f);
            float dist = wave.Progress * halfPerimeter;
            float alpha = Math.Clamp(0.88f * fade * wave.Strength * power, 0f, 1f);
            if (alpha <= 0.01f)
                continue;

            DrawSymmetricPulse(ctx.Canvas, w, h, dist, sigma, waveDepth, wave.Color, alpha);
        }
    }

    private static void DrawSymmetricPulse(
        ID2D1DeviceContext canvas,
        float w,
        float h,
        float centerDist,
        float sigma,
        float depth,
        RgbColor color,
        float alpha)
    {
        float halfW = w * 0.5f;
        float pBottomEnd = halfW;
        float pSideEnd = halfW + h;

        const int steps = 14;
        float span = sigma * 2.2f;
        for (int i = -steps / 2; i <= steps / 2; i++)
        {
            float offset = (i / (float)(steps / 2)) * span;
            float d = centerDist + offset;
            if (d < 0f || d > halfW + h + halfW)
                continue;

            float g = MathF.Exp(-(offset * offset) / (2f * sigma * sigma));
            float segAlpha = alpha * g;
            if (segAlpha < 0.02f)
                continue;

            float segLen = (span * 2f) / steps * 1.35f;
            float segDepth = depth * (0.55f + 0.65f * g);
            var col = RgbColor.Lerp(color, RgbColor.White, g * 0.35f);

            if (d <= pBottomEnd)
            {
                // Bottom edge moving outward from center
                float rx = halfW + d;
                float lx = halfW - d;
                DrawRadialGlowDot(canvas, rx, h, segLen, segDepth, col, segAlpha);
                DrawRadialGlowDot(canvas, lx, h, segLen, segDepth, col, segAlpha);
            }
            else if (d <= pSideEnd)
            {
                // Left & right sides moving upward
                float y = h - (d - pBottomEnd);
                DrawRadialGlowDot(canvas, w, y, segDepth, segLen, col, segAlpha);
                DrawRadialGlowDot(canvas, 0f, y, segDepth, segLen, col, segAlpha);
            }
            else
            {
                // Top edge converging toward top center
                float tx = d - pSideEnd;
                DrawRadialGlowDot(canvas, w - tx, 0f, segLen, segDepth, col, segAlpha);
                DrawRadialGlowDot(canvas, tx, 0f, segLen, segDepth, col, segAlpha);
            }
        }
    }

    private static void DrawRadialGlowDot(
        ID2D1DeviceContext canvas,
        float cx,
        float cy,
        float rx,
        float ry,
        RgbColor color,
        float alpha)
    {
        GradientStop[] stops =
        [
            new(0.0f, new Color4(color.Rf, color.Gf, color.Bf, alpha)),
            new(0.55f, new Color4(color.Rf, color.Gf, color.Bf, alpha * 0.34f)),
            new(1.0f, new Color4(color.Rf, color.Gf, color.Bf, 0f))
        ];

        using var stopCol = canvas.CreateGradientStopCollection(stops, Gamma.Linear, ExtendMode.Clamp);
        using var brush = canvas.CreateRadialGradientBrush(
            new RadialGradientBrushProperties(new Vector2(cx, cy), Vector2.Zero, rx, ry),
            stopCol);
        canvas.FillEllipse(new Ellipse(new Vector2(cx, cy), rx, ry), brush);
    }

    private static void DrawBaseRim(ID2D1DeviceContext canvas, float w, float h, float depth, float alpha, RgbColor col)
    {
        depth = Math.Min(depth, Math.Min(w, h) * 0.35f);
        GradientStop[] stops =
        [
            new(0f, new Color4(col.Rf, col.Gf, col.Bf, alpha)),
            new(1f, new Color4(col.Rf, col.Gf, col.Bf, 0f))
        ];

        using var stopCol = canvas.CreateGradientStopCollection(stops, Gamma.Linear, ExtendMode.Clamp);

        using (var top = canvas.CreateLinearGradientBrush(new LinearGradientBrushProperties(new(0, 0), new(0, depth)), stopCol))
            canvas.FillRectangle(new Rect(0, 0, w, depth), top);
        using (var bot = canvas.CreateLinearGradientBrush(new LinearGradientBrushProperties(new(0, h), new(0, h - depth)), stopCol))
            canvas.FillRectangle(new Rect(0, h - depth, w, depth), bot);
        using (var left = canvas.CreateLinearGradientBrush(new LinearGradientBrushProperties(new(0, 0), new(depth, 0)), stopCol))
            canvas.FillRectangle(new Rect(0, 0, depth, h), left);
        using (var right = canvas.CreateLinearGradientBrush(new LinearGradientBrushProperties(new(w, 0), new(w - depth, 0)), stopCol))
            canvas.FillRectangle(new Rect(w - depth, 0, depth, h), right);
    }
}
