using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Light;

/// <summary>
/// Screen-edge light whose thickness and brightness punch directly with bass energy and beat hits.
/// </summary>
public sealed class PulseLightStyle : ID2DLightStyle
{
    public string Id => "pulse";
    public string DisplayName => "Pulse";
    public string Description => "Edge thickness and brightness punch directly with bass energy.";
    public bool IsAnimated => true;

    private float _smoothBass;
    private float _beatPunch;
    private float _hueShift;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        if (w <= 2f || h <= 2f)
            return;

        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.1f);
        float bassTarget = Math.Clamp(frame.BassLevel, 0f, 1f);
        _smoothBass += (bassTarget - _smoothBass) * (bassTarget > _smoothBass ? 0.65f : 0.12f);

        if (frame.BeatTriggered)
            _beatPunch = 1f;
        else
            _beatPunch = MathF.Max(0f, _beatPunch - dt * 3.4f);

        _hueShift = (_hueShift + dt * 0.035f * Math.Clamp(frame.Speed, 0.05f, 4f)) % 1f;

        float power = Math.Clamp(frame.Brightness, 0f, 1.5f);
        if (power <= 0.001f)
            return;

        float energy = Math.Clamp(_smoothBass * 0.85f + _beatPunch * 0.55f, 0f, 1.35f);
        float depth = Math.Clamp(frame.Thickness, 6f, 160f) * (0.45f + energy * 1.45f);
        float alpha = Math.Clamp((0.18f + energy * 0.72f) * power, 0f, 1f);

        var cTop = FlowLightStyle.SampleTriplet(frame.Color0, frame.Color1, frame.Color2, _hueShift);
        var cRight = FlowLightStyle.SampleTriplet(frame.Color0, frame.Color1, frame.Color2, _hueShift + 0.33f);
        var cBottom = FlowLightStyle.SampleTriplet(frame.Color0, frame.Color1, frame.Color2, _hueShift + 0.66f);

        // Wide bloom layer
        DrawPulseEdges(ctx.Canvas, w, h, depth * 2.2f, alpha * 0.42f, cTop, cRight, cBottom);
        // Core pulse layer
        DrawPulseEdges(ctx.Canvas, w, h, depth, alpha * 0.78f, cTop, cRight, cBottom);
        // Crisp white-hot beat edge
        var hot = RgbColor.Lerp(cTop, RgbColor.White, 0.45f + _beatPunch * 0.45f);
        DrawPulseEdges(ctx.Canvas, w, h, Math.Max(2.5f, 2f + energy * 7f), Math.Clamp((0.35f + _beatPunch * 0.65f) * power, 0f, 1f), hot, hot, hot);
    }

    private static void DrawPulseEdges(
        ID2D1DeviceContext canvas,
        float w,
        float h,
        float depth,
        float alpha,
        RgbColor cTop,
        RgbColor cSide,
        RgbColor cBottom)
    {
        depth = Math.Min(depth, Math.Min(w, h) * 0.45f);
        alpha = Math.Clamp(alpha, 0f, 1f);

        DrawStrip(canvas, new Rect(0, 0, w, depth), new Vector2(0, 0), new Vector2(0, depth), cTop, alpha);
        DrawStrip(canvas, new Rect(0, h - depth, w, depth), new Vector2(0, h), new Vector2(0, h - depth), cBottom, alpha);
        DrawStrip(canvas, new Rect(0, 0, depth, h), new Vector2(0, 0), new Vector2(depth, 0), cSide, alpha);
        DrawStrip(canvas, new Rect(w - depth, 0, depth, h), new Vector2(w, 0), new Vector2(w - depth, 0), cSide, alpha);
    }

    private static void DrawStrip(ID2D1DeviceContext canvas, Rect rect, Vector2 start, Vector2 end, RgbColor col, float alpha)
    {
        GradientStop[] stops =
        [
            new(0.00f, new Color4(col.Rf, col.Gf, col.Bf, alpha)),
            new(0.35f, new Color4(col.Rf, col.Gf, col.Bf, alpha * 0.42f)),
            new(0.72f, new Color4(col.Rf, col.Gf, col.Bf, alpha * 0.11f)),
            new(1.00f, new Color4(col.Rf, col.Gf, col.Bf, 0f))
        ];

        using var stopCol = canvas.CreateGradientStopCollection(stops, Gamma.Linear, ExtendMode.Clamp);
        using var brush = canvas.CreateLinearGradientBrush(new LinearGradientBrushProperties(start, end), stopCol);
        canvas.FillRectangle(rect, brush);
    }
}
