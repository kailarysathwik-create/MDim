using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.DirectWrite;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>7. Variable weight: font weight grows smoothly from Light to ExtraBold as each word is sung.</summary>
public sealed class VariableWeightLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-variable-weight";
    public string DisplayName => "Variable weight";
    public string Description => "Weight grows as the word is sung.";

    public void Render(in D2DRenderContext ctx)
    {
        if (!TextEffectHelper.TryBuildWindow(in ctx, out var win))
            return;

        var c = ctx.Canvas;
        var accent = TextEffectHelper.AlbumColor(ctx.Frame);
        using var baseFmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize,
            win.HasIndicScript ? FontWeight.Normal : FontWeight.SemiBold, TextAlignment.Leading);

        var (xs, widths, totalW, h) = TextEffectHelper.MeasureWords(ctx.DWrite, baseFmt, win.Words);
        float startX = win.CenterX - totalW * 0.5f;
        float topY = win.CenterY - h * 0.5f;

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            var weight = win.HasIndicScript
                ? FontWeight.Normal
                : word.IsSung
                    ? FontWeight.Bold
                    : word.IsActive
                        ? MapWeight(word.Progress)
                        : FontWeight.Light;

            using var fmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize, weight, TextAlignment.Leading);
            var col = word.IsActive ? accent : TextEffectHelper.NoirWhite;
            float a = (word.IsActive ? 1f : word.IsSung ? 0.72f : 0.28f) * win.Alpha;
            TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, word.Text, startX + xs[i], topY, widths[i] + 24f, h,
                TextEffectHelper.ToColor4(col, a));
        }
    }

    private static FontWeight MapWeight(float prog)
    {
        int raw = (int)MathF.Round(300f + Math.Clamp(prog, 0f, 1f) * 500f);
        return raw switch
        {
            < 350 => FontWeight.Light,
            < 450 => FontWeight.Normal,
            < 550 => FontWeight.Medium,
            < 650 => FontWeight.SemiBold,
            < 750 => FontWeight.Bold,
            _ => FontWeight.ExtraBold
        };
    }
}
