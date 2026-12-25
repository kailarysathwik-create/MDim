using System.Numerics;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.DirectWrite;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>14. Text on a path: words travel gently along a flowing sine wave curve.</summary>
public sealed class TextOnPathLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-text-on-path";
    public string DisplayName => "Text on a path";
    public string Description => "Words travel along a gentle wave.";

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
        float t = (float)ctx.Frame.ElapsedSeconds;
        float amp = Math.Clamp(h * 0.32f, 16f, 34f);

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            float wx = startX + xs[i];
            float norm = (xs[i] + widths[i] * 0.5f) / Math.Max(1f, totalW);
            float phase = norm * MathF.PI * 2f - t * 2.1f;
            float waveY = MathF.Sin(phase) * amp;
            float slopeDeg = MathF.Cos(phase) * 9.5f;

            var pivot = new Vector2(wx + widths[i] * 0.5f, topY + waveY + h * 0.5f);
            var prev = c.Transform;
            c.Transform = Matrix3x2.CreateRotation(slopeDeg * MathF.PI / 180f, pivot) * prev;

            var col = word.IsActive ? accent : TextEffectHelper.NoirWhite;
            float a = (word.IsActive ? 1f : word.IsSung ? 0.68f : 0.30f) * win.Alpha;
            TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, word.Text, wx, topY + waveY, widths[i], h,
                TextEffectHelper.ToColor4(col, a));

            c.Transform = prev;
        }
    }
}
