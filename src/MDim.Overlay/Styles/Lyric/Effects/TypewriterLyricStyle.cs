using System.Numerics;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>2. Typewriter: characters/clusters type in sequentially with an album-cover-color cursor.</summary>
public sealed class TypewriterLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-typewriter";
    public string DisplayName => "Typewriter";
    public string Description => "Characters type with album cover color cursor.";
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.Ascii;

    public void Render(in D2DRenderContext ctx)
    {
        if (!TextEffectHelper.TryBuildWindow(in ctx, out var win))
            return;

        var c = ctx.Canvas;
        var accent = TextEffectHelper.AlbumColor(ctx.Frame);
        using var fmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize,
            win.HasIndicScript ? FontWeight.Normal : FontWeight.SemiBold, TextAlignment.Leading);

        var (xs, widths, totalW, h) = TextEffectHelper.MeasureWords(ctx.DWrite, fmt, win.Words);
        float startX = win.CenterX - totalW * 0.5f;
        float topY = win.CenterY - h * 0.5f;

        using var cursorBrush = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(accent, win.Alpha));

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            if (!word.IsSung && !word.IsActive)
                continue;

            string display;
            if (word.IsSung)
            {
                display = word.Text;
            }
            else
            {
                var clusters = TextEffectHelper.SplitClusters(word.Text);
                int shown = Math.Clamp((int)MathF.Ceiling(word.Entrance * clusters.Length), 1, clusters.Length);
                display = string.Concat(clusters.Take(shown));
            }

            float wx = startX + xs[i];
            var col = TextEffectHelper.ToColor4(word.IsActive ? TextEffectHelper.NoirWhite : TextEffectHelper.NoirWhite,
                (word.IsActive ? 1f : 0.62f) * win.Alpha);
            TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, display, wx, topY, widths[i], h, col);

            if (word.IsActive)
            {
                using var m = ctx.DWrite.CreateTextLayout(display, fmt, widths[i] + 60f, h + 12f);
                float cx = wx + m.Metrics.WidthIncludingTrailingWhitespace + 4f;
                bool blink = Math.Floor(ctx.Frame.ElapsedSeconds * 2.5) % 2 == 0 || word.Entrance < 0.99f;
                if (blink)
                    c.FillRectangle(new Rect(cx, topY + h * 0.14f, Math.Max(4f, win.FontSize * 0.085f), h * 0.72f), cursorBrush);
            }
        }
    }
}
