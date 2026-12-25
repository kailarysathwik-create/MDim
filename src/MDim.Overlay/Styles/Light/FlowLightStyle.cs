using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Light;

/// <summary>
/// Three-colour gradient light that orbits continuously around all four edges of the screen,
/// breathing in thickness and intensity with the bass energy and beat hits.
/// </summary>
public sealed class FlowLightStyle : ID2DLightStyle
{
    public string Id => "flow";
    public string DisplayName => "Flow";
    public string Description => "Three-colour glow orbiting around the screen edges, pulsing with bass.";
    public bool IsAnimated => true;

    private float _phase;
    private float _beatFlash;

    public void Render(in D2DRenderContext ctx)
    {
        var canvas = ctx.Canvas;
        var frame = ctx.Frame;
        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        if (w <= 2f || h <= 2f)
            return;

        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.1f);
        float speed = Math.Clamp(frame.Speed, 0.05f, 4f);
        float bass = Math.Clamp(frame.BassLevel, 0f, 1f);

        _phase = (_phase + dt * 0.14f * speed) % 1f;
        if (frame.BeatTriggered)
            _beatFlash = 1f;
        else
            _beatFlash = MathF.Max(0f, _beatFlash - dt * 3.8f);

        float power = Math.Clamp(frame.Brightness, 0f, 1.5f);
        if (power <= 0.001f)
            return;

        float audioBoost = 0.55f + bass * 0.65f + _beatFlash * 0.35f;
        float baseDepth = Math.Clamp(frame.Thickness, 6f, 160f) * (0.85f + bass * 0.55f + _beatFlash * 0.25f);

        // Layer 1: wide ambient bloom
        DrawPerimeterFlow(canvas, w, h, baseDepth * 2.3f, 0.32f * power * audioBoost, _phase, frame);
        // Layer 2: mid glow
        DrawPerimeterFlow(canvas, w, h, baseDepth * 1.0f, 0.56f * power * audioBoost, _phase + 0.015f, frame);
        // Layer 3: crisp bright rim
        DrawPerimeterFlow(canvas, w, h, Math.Max(3f, baseDepth * 0.22f), Math.Clamp(0.82f * power * (0.8f + bass * 0.35f), 0f, 1f), _phase + 0.03f, frame);
    }

    private static void DrawPerimeterFlow(
        ID2D1DeviceContext canvas,
        float w,
        float h,
        float depth,
        float alpha,
        float phase,
        in StyleFrameContext frame)
    {
        depth = Math.Min(depth, Math.Min(w, h) * 0.44f);
        alpha = Math.Clamp(alpha, 0f, 1f);

        // Draw segmented edge strips along the 4 sides so colours visibly glide across corners.
        const int hSegments = 12;
        const int vSegments = 8;

        // Top (left -> right): perimeter 0.00 -> 0.25
        float segW = w / hSegments;
        for (int i = 0; i < hSegments; i++)
        {
            float t = ((i + 0.5f) / hSegments) * 0.25f + phase;
            var col = SampleTriplet(frame.Color0, frame.Color1, frame.Color2, t);
            DrawEdgeSlice(canvas, new Rect(i * segW - 0.5f, 0, segW + 1f, depth),
                new Vector2(0, 0), new Vector2(0, depth), col, alpha);
        }

        // Right (top -> bottom): perimeter 0.25 -> 0.50
        float segH = h / vSegments;
        for (int i = 0; i < vSegments; i++)
        {
            float t = 0.25f + ((i + 0.5f) / vSegments) * 0.25f + phase;
            var col = SampleTriplet(frame.Color0, frame.Color1, frame.Color2, t);
            DrawEdgeSlice(canvas, new Rect(w - depth, i * segH - 0.5f, depth, segH + 1f),
                new Vector2(w, 0), new Vector2(w - depth, 0), col, alpha);
        }

        // Bottom (right -> left): perimeter 0.50 -> 0.75
        for (int i = 0; i < hSegments; i++)
        {
            float t = 0.50f + ((i + 0.5f) / hSegments) * 0.25f + phase;
            var col = SampleTriplet(frame.Color0, frame.Color1, frame.Color2, t);
            float x = w - (i + 1) * segW;
            DrawEdgeSlice(canvas, new Rect(x - 0.5f, h - depth, segW + 1f, depth),
                new Vector2(0, h), new Vector2(0, h - depth), col, alpha);
        }

        // Left (bottom -> top): perimeter 0.75 -> 1.00
        for (int i = 0; i < vSegments; i++)
        {
            float t = 0.75f + ((i + 0.5f) / vSegments) * 0.25f + phase;
            var col = SampleTriplet(frame.Color0, frame.Color1, frame.Color2, t);
            float y = h - (i + 1) * segH;
            DrawEdgeSlice(canvas, new Rect(0, y - 0.5f, depth, segH + 1f),
                new Vector2(0, 0), new Vector2(depth, 0), col, alpha);
        }
    }

    private static void DrawEdgeSlice(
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
            new(0.30f, new Color4(color.Rf, color.Gf, color.Bf, alpha * 0.46f)),
            new(0.68f, new Color4(color.Rf, color.Gf, color.Bf, alpha * 0.14f)),
            new(1.00f, new Color4(color.Rf, color.Gf, color.Bf, 0f))
        ];

        using var stopCol = canvas.CreateGradientStopCollection(stops, Gamma.Linear, ExtendMode.Clamp);
        using var brush = canvas.CreateLinearGradientBrush(new LinearGradientBrushProperties(start, end), stopCol);
        canvas.FillRectangle(rect, brush);
    }

    internal static RgbColor SampleTriplet(RgbColor c0, RgbColor c1, RgbColor c2, float t)
    {
        t -= MathF.Floor(t);
        float scaled = t * 3f;
        if (scaled < 1f)
            return RgbColor.Lerp(c0, c1, scaled);
        if (scaled < 2f)
            return RgbColor.Lerp(c1, c2, scaled - 1f);
        return RgbColor.Lerp(c2, c0, scaled - 2f);
    }
}
