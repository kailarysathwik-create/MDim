using System.Numerics;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>5. Gradient flow: album cover color-to-white gradient sweeps continuously through the text.</summary>
public sealed class GradientFlowLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-gradient-flow";
    public string DisplayName => "Gradient flow";
    public string Description => "Album cover color-to-white gradient moves through text.";

    public void Render(in D2DRenderContext ctx)
    {
        if (!TextEffectHelper.TryBuildWindow(in ctx, out var win))
            return;

        var c = ctx.Canvas;
        var accent = TextEffectHelper.AlbumColor(ctx.Frame);
        using var fmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize,
            win.HasIndicScript ? FontWeight.Normal : FontWeight.Bold, TextAlignment.Center);

        var (_, _, totalW, h) = TextEffectHelper.MeasureWords(ctx.DWrite, fmt, win.Words);
        float startX = win.CenterX - totalW * 0.5f;
        float topY = win.CenterY - h * 0.5f;
        float phase = (float)(ctx.Frame.ElapsedSeconds * 0.65 % 1.0);
        float shift = (phase * 2f - 0.5f) * totalW;

        var stops = new[]
        {
            new GradientStop(0.0f, TextEffectHelper.ToColor4(accent, win.Alpha)),
            new GradientStop(0.35f, TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, win.Alpha)),
            new GradientStop(0.68f, TextEffectHelper.ToColor4(TextEffectHelper.NoirRed, win.Alpha)),
            new GradientStop(1.0f, TextEffectHelper.ToColor4(accent, win.Alpha))
        };
        using var coll = c.CreateGradientStopCollection(stops, Gamma.Linear, ExtendMode.Mirror);
        using var brush = c.CreateLinearGradientBrush(
            new LinearGradientBrushProperties(new Vector2(startX + shift, topY), new Vector2(startX + shift + totalW * 0.85f, topY + h * 0.25f)),
            coll);

        using var layout = ctx.DWrite.CreateTextLayout(win.FullText, fmt, Math.Max(40f, totalW + 80f), h + 20f);
        using var shadow = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirBlack, 0.72f * win.Alpha));
        float lx = win.CenterX - (totalW + 80f) * 0.5f;
        c.DrawTextLayout(new Vector2(lx + 2.5f, topY + 3.5f), layout, shadow);
        c.DrawTextLayout(new Vector2(lx, topY), layout, brush);
    }
}
