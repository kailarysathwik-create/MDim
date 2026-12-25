using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Light;

/// <summary>
/// Steady gradient screen-edge glow with layered bloom, mid glow, and crisp rim.
/// </summary>
public sealed class StillLightStyle : ID2DLightStyle
{
    public string Id => "still";
    public string DisplayName => "Still";
    public string Description => "Steady edge gradient with layered bloom and crisp rim.";
    public bool IsAnimated => false;

    public void Render(in D2DRenderContext ctx)
    {
        var canvas = ctx.Canvas;
        var frame = ctx.Frame;
        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        if (w <= 2f || h <= 2f)
            return;

        float baseThickness = Math.Clamp(frame.Thickness, 4f, 160f);
        float power = Math.Clamp(frame.Brightness, 0f, 1.5f);
        if (power <= 0.001f)
            return;

        // Three concentric edge layers inspired by layered bloom / soft glow / crisp edge.
        DrawEdgeLayer(canvas, w, h, baseThickness * 2.4f, 0.34f * power, frame.Color0, frame.Color1, frame.Color2);
        DrawEdgeLayer(canvas, w, h, baseThickness * 1.0f, 0.56f * power, frame.Color0, frame.Color1, frame.Color2);
        DrawEdgeLayer(canvas, w, h, Math.Max(2.5f, baseThickness * 0.22f), 0.90f * power, frame.Color0, frame.Color1, frame.Color2);
    }

    private static void DrawEdgeLayer(
        ID2D1DeviceContext canvas,
        float w,
        float h,
        float depth,
        float alpha,
        RgbColor c0,
        RgbColor c1,
        RgbColor c2)
    {
        depth = Math.Min(depth, Math.Min(w, h) * 0.45f);
        alpha = Math.Clamp(alpha, 0f, 1f);

        // Top edge (c0 -> c1)
        DrawEdgeStrip(
            canvas,
            new Rect(0, 0, w, depth),
            new Vector2(0, 0),
            new Vector2(0, depth),
            RgbColor.Lerp(c0, c1, 0.3f),
            alpha);

        // Bottom edge (c1 -> c2)
        DrawEdgeStrip(
            canvas,
            new Rect(0, h - depth, w, depth),
            new Vector2(0, h),
            new Vector2(0, h - depth),
            RgbColor.Lerp(c1, c2, 0.65f),
            alpha);

        // Left edge (c0)
        DrawEdgeStrip(
            canvas,
            new Rect(0, 0, depth, h),
            new Vector2(0, 0),
            new Vector2(depth, 0),
            c0,
            alpha);

        // Right edge (c2)
        DrawEdgeStrip(
            canvas,
            new Rect(w - depth, 0, depth, h),
            new Vector2(w, 0),
            new Vector2(w - depth, 0),
            c2,
            alpha);
    }

    private static void DrawEdgeStrip(
        ID2D1DeviceContext canvas,
        Rect rect,
        Vector2 start,
        Vector2 end,
        RgbColor color,
        float alpha)
    {
        GradientStop[] stops =
        [
            new(0.00f, new Color4(color.Rf, color.Gf, color.Bf, alpha)),
            new(0.32f, new Color4(color.Rf, color.Gf, color.Bf, alpha * 0.48f)),
            new(0.70f, new Color4(color.Rf, color.Gf, color.Bf, alpha * 0.14f)),
            new(1.00f, new Color4(color.Rf, color.Gf, color.Bf, 0f))
        ];

        using var stopCollection = canvas.CreateGradientStopCollection(stops, Gamma.Linear, ExtendMode.Clamp);
        using var brush = canvas.CreateLinearGradientBrush(
            new LinearGradientBrushProperties(start, end),
            stopCollection);

        canvas.FillRectangle(rect, brush);
    }
}
