using System.Numerics;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>6. Word stagger: words enter one after another with crisp vertical settle and scale.</summary>
public sealed class WordStaggerLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-word-stagger";
    public string DisplayName => "Word stagger";
    public string Description => "Words enter one after another.";

    public void Render(in D2DRenderContext ctx)
    {
        if (!TextEffectHelper.TryBuildWindow(in ctx, out var win))
            return;

        var c = ctx.Canvas;
        var accent = TextEffectHelper.AlbumColor(ctx.Frame);
        using var fmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize,
            win.HasIndicScript ? FontWeight.Normal : FontWeight.Bold, TextAlignment.Leading);

        var (xs, widths, totalW, h) = TextEffectHelper.MeasureWords(ctx.DWrite, fmt, win.Words);
        float startX = win.CenterX - totalW * 0.5f;
        float topY = win.CenterY - h * 0.5f;

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            if (!word.IsSung && !word.IsActive)
                continue;

            float e = word.IsSung ? 1f : word.Entrance;
            float yOff = (1f - e) * 28f;
            float scale = 0.88f + e * 0.12f;
            float wx = startX + xs[i];
            float wy = topY + yOff;
            var center = new Vector2(wx + widths[i] * 0.5f, wy + h * 0.5f);

            var prev = c.Transform;
            c.Transform = Matrix3x2.CreateScale(scale, scale, center) * prev;
            var col = word.IsActive ? accent : TextEffectHelper.NoirWhite;
            float a = (word.IsActive ? e : 0.65f) * win.Alpha;
            TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, word.Text, wx, wy, widths[i], h,
                TextEffectHelper.ToColor4(col, a));
            c.Transform = prev;
        }
    }
}
