using System.Numerics;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>10. Rotating word: words roll in smoothly like a vertical slot drum.</summary>
public sealed class RotatingWordLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-rotating-word";
    public string DisplayName => "Rotating word";
    public string Description => "Words roll in on a vertical drum.";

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

        c.PushAxisAlignedClip(new Rect(startX - 28f, topY - h * 0.35f, totalW + 56f, h * 1.7f), AntialiasMode.PerPrimitive);
        try
        {
            for (int i = 0; i < win.Words.Length; i++)
            {
                var word = win.Words[i];
                if (!word.IsSung && !word.IsActive)
                    continue;

                float e = word.IsSung ? 1f : word.Entrance;
                float angle = (1f - e) * MathF.PI * 0.5f;
                float scaleY = MathF.Max(0.12f, MathF.Cos(angle));
                float dy = MathF.Sin(angle) * h * 0.85f;
                float wx = startX + xs[i];
                float wy = topY + dy;

                var prev = c.Transform;
                c.Transform = Matrix3x2.CreateScale(1f, scaleY, new Vector2(wx + widths[i] * 0.5f, wy + h * 0.5f)) * prev;
                var col = word.IsActive ? accent : TextEffectHelper.NoirWhite;
                float a = (word.IsActive ? Math.Clamp(e * 1.25f, 0f, 1f) : 0.55f) * win.Alpha;
                TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, word.Text, wx, wy, widths[i], h,
                    TextEffectHelper.ToColor4(col, a));
                c.Transform = prev;
            }
        }
        finally
        {
            c.PopAxisAlignedClip();
        }
    }
}
