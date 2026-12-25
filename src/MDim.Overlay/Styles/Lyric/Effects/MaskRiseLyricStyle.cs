using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>4. Mask rise: words/letters rise cleanly from behind a hidden horizontal mask line.</summary>
public sealed class MaskRiseLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-mask-rise";
    public string DisplayName => "Mask rise";
    public string Description => "Letters rise from behind a hidden line.";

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

        var clipRect = new Rect(startX - 24f, topY - 12f, totalW + 48f, h + 16f);
        c.PushAxisAlignedClip(clipRect, AntialiasMode.PerPrimitive);
        try
        {
            for (int i = 0; i < win.Words.Length; i++)
            {
                var word = win.Words[i];
                if (!word.IsSung && !word.IsActive)
                    continue;

                float rise = word.IsSung ? 0f : (1f - word.Entrance) * h * 1.05f;
                var col = word.IsActive
                    ? TextEffectHelper.NoirWhite
                    : TextEffectHelper.NoirWhite;
                float a = (word.IsActive ? 1f : 0.55f) * win.Alpha;
                TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, word.Text, startX + xs[i], topY + rise, widths[i], h,
                    TextEffectHelper.ToColor4(col, a));
            }
        }
        finally
        {
            c.PopAxisAlignedClip();
        }

        // Crisp subtle reveal beam along the mask line during active entrance
        var active = win.Words[win.ActiveLocalIndex];
        if (active.Entrance < 0.99f)
        {
            using var beam = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(accent, (1f - active.Entrance) * 0.85f * win.Alpha));
            float lineY = topY + h + 2f;
            float ax = startX + xs[win.ActiveLocalIndex];
            c.DrawLine(new(ax, lineY), new(ax + widths[win.ActiveLocalIndex], lineY), beam, 2f);
        }
    }
}
