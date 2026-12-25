using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>8. Marker highlight: album cover color marker stroke sweeps cleanly behind the active word.</summary>
public sealed class MarkerHighlightLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-marker-highlight";
    public string DisplayName => "Marker highlight";
    public string Description => "Album cover color marker stroke sweeps behind the word.";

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

        using var marker = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(accent, 0.88f * win.Alpha));
        using var markerFade = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(accent, 0.28f * win.Alpha));

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            float wx = startX + xs[i];
            float padX = win.FontSize * 0.16f;
            float markY = topY + h * 0.18f;
            float markH = h * 0.68f;

            if (word.IsActive)
            {
                float mw = (widths[i] + padX * 2f) * Math.Clamp(word.Entrance, 0.08f, 1f);
                c.FillRoundedRectangle(new RoundedRectangle(new System.Drawing.RectangleF(wx - padX, markY, mw, markH), 10f, 10f), marker);
            }
            else if (word.IsSung)
            {
                c.FillRoundedRectangle(new RoundedRectangle(new System.Drawing.RectangleF(wx - padX, markY, widths[i] + padX * 2f, markH), 10f, 10f), markerFade);
            }

            var textCol = word.IsActive ? TextEffectHelper.NoirBlack : TextEffectHelper.NoirWhite;
            float a = (word.IsActive ? 1f : word.IsSung ? 0.72f : 0.30f) * win.Alpha;
            TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, word.Text, wx, topY, widths[i], h,
                TextEffectHelper.ToColor4(textCol, a), word.IsActive ? 0f : 0.55f);
        }
    }
}
