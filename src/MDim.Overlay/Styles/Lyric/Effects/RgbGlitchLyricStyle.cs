using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.DirectWrite;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>13. RGB glitch: short chromatic channel split on strong beats (capped at &lt;= 3 Hz).</summary>
public sealed class RgbGlitchLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-rgb-glitch";
    public string DisplayName => "RGB glitch";
    public string Description => "Short channel split on strong beats.";

    public void Render(in D2DRenderContext ctx)
    {
        if (!TextEffectHelper.TryBuildWindow(in ctx, out var win))
            return;

        var c = ctx.Canvas;
        using var fmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize,
            win.HasIndicScript ? FontWeight.Normal : FontWeight.ExtraBold, TextAlignment.Leading);

        var (xs, widths, totalW, h) = TextEffectHelper.MeasureWords(ctx.DWrite, fmt, win.Words);
        float startX = win.CenterX - totalW * 0.5f;
        float topY = win.CenterY - h * 0.5f;

        // Safe flash gate: max 3 Hz trigger windows
        int tick = TextEffectHelper.SafeFlashTick(ctx.Frame.ElapsedSeconds, 3.0);
        bool strongBeat = ctx.Frame.BassLevel > 0.55f || ctx.Frame.BeatTriggered;
        float split = strongBeat ? (5f + ctx.Frame.BassLevel * 8f) : 0f;
        float dir = (tick % 2 == 0) ? 1f : -1f;

        using var redBrush = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirRed, 0.85f * win.Alpha));
        using var whiteGhost = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.AlbumColor(ctx.Frame), 0.72f * win.Alpha));
        using var mainBrush = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, win.Alpha));

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            float wx = startX + xs[i];
            using var layout = ctx.DWrite.CreateTextLayout(word.Text, fmt, widths[i] + 80f, h + 16f);

            if (word.IsActive && split > 0.5f)
            {
                c.DrawTextLayout(new Vector2(wx - split * dir, topY - 1f), layout, redBrush);
                c.DrawTextLayout(new Vector2(wx + split * dir, topY + 1f), layout, whiteGhost);
            }

            mainBrush.Color = TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite,
                (word.IsActive ? 1f : word.IsSung ? 0.65f : 0.28f) * win.Alpha);
            c.DrawTextLayout(new Vector2(wx, topY), layout, mainBrush);
        }
    }
}
