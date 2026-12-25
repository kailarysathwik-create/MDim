using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.DirectWrite;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>11. Scroll reveal: previous, active, and next phrases scroll upward and brighten as sung.</summary>
public sealed class ScrollRevealLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-scroll-reveal";
    public string DisplayName => "Scroll reveal";
    public string Description => "Lines scroll up and brighten as sung.";

    public void Render(in D2DRenderContext ctx)
    {
        if (!TextEffectHelper.TryBuildWindow(in ctx, out var win))
            return;

        var c = ctx.Canvas;
        var lines = ctx.Frame.Lines;
        int curLineIdx = ctx.Frame.CurrentLineIndex;
        var active = win.Words[win.ActiveLocalIndex];
        float scrollShift = (1f - active.Entrance) * 18f;
        float rowGap = win.FontSize * 1.38f;

        // Previous line faint above
        if (lines is not null && curLineIdx > 0)
        {
            string prevText = lines[curLineIdx - 1].Text;
            float pSize = win.FontSize * 0.62f;
            using var pFmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, pSize,
                win.HasIndicScript ? FontWeight.Normal : FontWeight.Medium, TextAlignment.Center);
            TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, pFmt, prevText,
                win.CenterX - win.MaxWidth * 0.5f, win.CenterY - rowGap - pSize * 0.6f - scrollShift * 0.3f,
                win.MaxWidth, pSize * 1.3f, TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, 0.28f * win.Alpha), 0.3f);
        }

        // Current 1-3 word phrase scrolling up & brightening
        using var fmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize,
            win.HasIndicScript ? FontWeight.Normal : FontWeight.Bold, TextAlignment.Leading);
        var (xs, widths, totalW, h) = TextEffectHelper.MeasureWords(ctx.DWrite, fmt, win.Words);
        float startX = win.CenterX - totalW * 0.5f;
        float topY = win.CenterY - h * 0.5f + scrollShift;

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            float bright = word.IsSung ? 0.80f : (word.IsActive ? 0.45f + word.Entrance * 0.55f : 0.26f);
            var col = word.IsActive ? TextEffectHelper.NoirWhite : TextEffectHelper.NoirWhite;
            TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, word.Text, startX + xs[i], topY, widths[i], h,
                TextEffectHelper.ToColor4(col, bright * win.Alpha));
        }

        // Next line preview below
        if (lines is not null && curLineIdx >= 0 && curLineIdx + 1 < lines.Count)
        {
            string nextText = lines[curLineIdx + 1].Text;
            float nSize = win.FontSize * 0.58f;
            using var nFmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, nSize,
                win.HasIndicScript ? FontWeight.Normal : FontWeight.Normal, TextAlignment.Center);
            TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, nFmt, nextText,
                win.CenterX - win.MaxWidth * 0.5f, win.CenterY + rowGap - nSize * 0.4f + scrollShift * 0.3f,
                win.MaxWidth, nSize * 1.3f, TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, 0.20f * win.Alpha), 0.2f);
        }
    }
}
