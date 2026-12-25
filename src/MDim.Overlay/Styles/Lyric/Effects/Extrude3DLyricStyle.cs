using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.DirectWrite;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>16. 3D extrude: chunky stacked solid depth layers with subtle perspective tilt.</summary>
public sealed class Extrude3DLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-3d-extrude";
    public string DisplayName => "3D extrude";
    public string Description => "Solid depth with a slight tilt.";

    public void Render(in D2DRenderContext ctx)
    {
        if (!TextEffectHelper.TryBuildWindow(in ctx, out var win))
            return;

        var c = ctx.Canvas;
        var accent = TextEffectHelper.AlbumColor(ctx.Frame);
        using var fmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize,
            win.HasIndicScript ? FontWeight.Normal : FontWeight.ExtraBold, TextAlignment.Leading);

        var (xs, widths, totalW, h) = TextEffectHelper.MeasureWords(ctx.DWrite, fmt, win.Words);
        float startX = win.CenterX - totalW * 0.5f;
        float topY = win.CenterY - h * 0.5f;

        var prev = c.Transform;
        var tilt = Matrix3x2.CreateSkew(-0.14f, -0.04f, new Vector2(win.CenterX, win.CenterY));
        c.Transform = tilt * prev;

        int depthSteps = 8;
        using var depthBrush = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(RgbColor.Lerp(accent, TextEffectHelper.NoirBlack, 0.58f), win.Alpha));
        using var faceBrush = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, win.Alpha));

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            float wx = startX + xs[i];
            using var layout = ctx.DWrite.CreateTextLayout(word.Text, fmt, widths[i] + 60f, h + 16f);

            int steps = word.IsActive ? depthSteps : 4;
            for (int d = steps; d >= 1; d--)
            {
                float shade = 0.25f + (1f - d / (float)steps) * 0.55f;
                depthBrush.Color = TextEffectHelper.ToColor4(
                    RgbColor.Lerp(word.IsActive ? accent : TextEffectHelper.NoirRed, TextEffectHelper.NoirBlack, 1f - shade),
                    (word.IsActive ? 0.92f : 0.40f) * win.Alpha);
                c.DrawTextLayout(new Vector2(wx + d * 1.45f, topY + d * 1.45f), layout, depthBrush);
            }

            faceBrush.Color = TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite,
                (word.IsActive ? 1f : word.IsSung ? 0.68f : 0.34f) * win.Alpha);
            c.DrawTextLayout(new Vector2(wx, topY), layout, faceBrush);
        }

        c.Transform = prev;
    }
}
