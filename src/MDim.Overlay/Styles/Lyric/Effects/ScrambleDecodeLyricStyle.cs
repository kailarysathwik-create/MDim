using System.Numerics;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>3. Scramble decode: random glyphs resolve left-to-right (flash rate capped at 3 Hz).</summary>
public sealed class ScrambleDecodeLyricStyle : ID2DLyricStyle
{
    private const string Pool = "#%&*+=?/\\0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    public string Id => "fx-scramble";
    public string DisplayName => "Scramble decode";
    public string Description => "Random glyphs resolve left to right.";
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.Ascii;

    public void Render(in D2DRenderContext ctx)
    {
        if (!TextEffectHelper.TryBuildWindow(in ctx, out var win))
            return;

        var c = ctx.Canvas;
        var accent = TextEffectHelper.AlbumColor(ctx.Frame);
        int flashTick = TextEffectHelper.SafeFlashTick(ctx.Frame.ElapsedSeconds, 3.0); // <= 3 flashes/sec

        using var fmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize,
            win.HasIndicScript ? FontWeight.Normal : FontWeight.Bold, TextAlignment.Leading);

        var (xs, widths, totalW, h) = TextEffectHelper.MeasureWords(ctx.DWrite, fmt, win.Words);
        float startX = win.CenterX - totalW * 0.5f;
        float topY = win.CenterY - h * 0.5f;

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            float wx = startX + xs[i];

            if (word.IsSung)
            {
                TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, word.Text, wx, topY, widths[i], h,
                    TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, 0.58f * win.Alpha));
                continue;
            }

            if (!word.IsActive)
            {
                TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, word.Text, wx, topY, widths[i], h,
                    TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, 0.20f * win.Alpha), 0.2f);
                continue;
            }

            var clusters = TextEffectHelper.SplitClusters(word.Text);
            int resolved = (int)MathF.Floor(word.Entrance * clusters.Length);
            var chars = new string[clusters.Length];
            for (int k = 0; k < clusters.Length; k++)
            {
                if (k < resolved || word.Entrance >= 0.99f)
                    chars[k] = clusters[k];
                else if (win.HasIndicScript)
                    chars[k] = clusters[(k + flashTick) % clusters.Length]; // Keep whole Indic clusters intact!
                else
                    chars[k] = Pool[Math.Abs(k * 17 + flashTick * 13 + word.GlobalIndex * 7) % Pool.Length].ToString();
            }

            var col = resolved >= clusters.Length ? TextEffectHelper.NoirWhite : accent;
            TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, string.Concat(chars), wx, topY, widths[i], h,
                TextEffectHelper.ToColor4(col, win.Alpha));
        }
    }
}
