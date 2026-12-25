using System.Numerics;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>17. Text mask: moving album cover light sweep shines strictly through the letterforms.</summary>
public sealed class TextMaskLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-text-mask";
    public string DisplayName => "Text mask";
    public string Description => "Moving album cover color light seen through letters.";

    public void Render(in D2DRenderContext ctx)
    {
        if (!TextEffectHelper.TryBuildWindow(in ctx, out var win))
            return;

        var c = ctx.Canvas;
        var c0 = ctx.Frame.Color0;
        var c1 = ctx.Frame.Color1;
        using var fmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize,
            win.HasIndicScript ? FontWeight.Normal : FontWeight.ExtraBold, TextAlignment.Center);

        var (_, _, totalW, h) = TextEffectHelper.MeasureWords(ctx.DWrite, fmt, win.Words);
        float t = (float)ctx.Frame.ElapsedSeconds;
        float sweepX = win.CenterX + MathF.Sin(t * 1.45f) * totalW * 0.45f;
        float sweepY = win.CenterY + MathF.Cos(t * 1.05f) * h * 0.25f;

        var stops = new[]
        {
            new GradientStop(0.00f, TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, win.Alpha)),
            new GradientStop(0.28f, TextEffectHelper.ToColor4(c0, win.Alpha)),
            new GradientStop(0.62f, TextEffectHelper.ToColor4(c1, win.Alpha)),
            new GradientStop(1.00f, TextEffectHelper.ToColor4(TextEffectHelper.NoirBlack, 0.92f * win.Alpha))
        };
        using var coll = c.CreateGradientStopCollection(stops);
        using var radial = c.CreateRadialGradientBrush(
            new RadialGradientBrushProperties(new Vector2(sweepX, sweepY), Vector2.Zero, Math.Max(140f, totalW * 0.65f), Math.Max(90f, h * 1.35f)),
            coll);

        using var layout = ctx.DWrite.CreateTextLayout(win.FullText, fmt, Math.Max(60f, totalW + 80f), h + 20f);
        float lx = win.CenterX - (totalW + 80f) * 0.5f;
        float ly = win.CenterY - h * 0.5f;

        // Soft rim silhouette so letters stay legible even in the darkest part of the mask sweep
        using var rim = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, 0.26f * win.Alpha));
        c.DrawTextLayout(new Vector2(lx - 1.2f, ly), layout, rim);
        c.DrawTextLayout(new Vector2(lx + 1.2f, ly), layout, rim);
        c.DrawTextLayout(new Vector2(lx, ly), layout, radial);
    }
}
