using System.Numerics;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>12. Outline to fill: hollow text fills left-to-right with album cover color over the word's duration.</summary>
public sealed class OutlineToFillLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-outline-to-fill";
    public string DisplayName => "Outline to fill";
    public string Description => "Outline fills with album cover color as sung.";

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

        using var outlineBrush = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, 0.62f * win.Alpha));
        using var fillBrush = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(accent, win.Alpha));

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            float wx = startX + xs[i];
            float w = widths[i];

            // Outer hollow ring simulated cleanly with 4 diagonal offsets (works on every script including Telugu/Hindi!)
            using var layout = ctx.DWrite.CreateTextLayout(word.Text, fmt, w + 60f, h + 16f);
            float o = 1.6f;
            c.DrawTextLayout(new Vector2(wx - o, topY), layout, outlineBrush);
            c.DrawTextLayout(new Vector2(wx + o, topY), layout, outlineBrush);
            c.DrawTextLayout(new Vector2(wx, topY - o), layout, outlineBrush);
            c.DrawTextLayout(new Vector2(wx, topY + o), layout, outlineBrush);

            using var darkCore = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirBlack, 0.85f * win.Alpha));
            c.DrawTextLayout(new Vector2(wx, topY), layout, darkCore);

            float fillFrac = word.IsSung ? 1f : (word.IsActive ? word.Progress : 0f);
            if (fillFrac > 0.01f)
            {
                c.PushAxisAlignedClip(new Rect(wx - 2f, topY - 4f, (w + 6f) * fillFrac, h + 12f), AntialiasMode.PerPrimitive);
                try
                {
                    c.DrawTextLayout(new Vector2(wx, topY), layout, fillBrush);
                }
                finally
                {
                    c.PopAxisAlignedClip();
                }
            }
        }
    }
}
