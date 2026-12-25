using System.Text.RegularExpressions;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>9. Number count-up: numeric tokens count up to the exact lyric value; other words use mask rise.</summary>
public sealed partial class NumberCountUpLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-number-count-up";
    public string DisplayName => "Number count-up";
    public string Description => "Numbers count up; other words use mask rise.";

    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitsRegex();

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

        c.PushAxisAlignedClip(new Rect(startX - 24f, topY - 12f, totalW + 48f, h + 16f), AntialiasMode.PerPrimitive);
        try
        {
            for (int i = 0; i < win.Words.Length; i++)
            {
                var word = win.Words[i];
                if (!word.IsSung && !word.IsActive)
                    continue;

                bool hasDigits = DigitsRegex().IsMatch(word.Text);
                string text = word.Text;
                float rise = 0f;

                if (hasDigits && word.IsActive && word.Entrance < 0.99f)
                {
                    text = DigitsRegex().Replace(word.Text, m =>
                    {
                        if (!long.TryParse(m.Value, out long target) || target <= 0)
                            return m.Value;
                        long current = (long)Math.Round(target * word.Entrance);
                        return current.ToString().PadLeft(m.Value.Length, '0');
                    });
                }
                else if (!hasDigits && word.IsActive)
                {
                    rise = (1f - word.Entrance) * h * 1.05f;
                }

                var col = hasDigits && word.IsActive ? accent : TextEffectHelper.NoirWhite;
                float a = (word.IsActive ? 1f : 0.60f) * win.Alpha;
                TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, text, startX + xs[i], topY + rise, widths[i], h,
                    TextEffectHelper.ToColor4(col, a));
            }
        }
        finally
        {
            c.PopAxisAlignedClip();
        }
    }
}
