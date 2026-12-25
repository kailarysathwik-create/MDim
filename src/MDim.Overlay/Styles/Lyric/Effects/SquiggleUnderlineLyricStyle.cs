using System.Numerics;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>15. Squiggle underline: hand-drawn wavy line animates smoothly underneath the active word.</summary>
public sealed class SquiggleUnderlineLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-squiggle-underline";
    public string DisplayName => "Squiggle underline";
    public string Description => "Hand-drawn line draws under the word.";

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

        using var strokeBrush = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(accent, 0.94f * win.Alpha));
        using var strokeStyle = c.Factory.CreateStrokeStyle(new StrokeStyleProperties
        {
            StartCap = CapStyle.Round,
            EndCap = CapStyle.Round,
            LineJoin = LineJoin.Round
        });

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            float wx = startX + xs[i];
            var col = TextEffectHelper.NoirWhite;
            float a = (word.IsActive ? 1f : word.IsSung ? 0.68f : 0.30f) * win.Alpha;
            TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, word.Text, wx, topY, widths[i], h,
                TextEffectHelper.ToColor4(col, a));

            if (word.IsActive || word.IsSung)
            {
                float drawFrac = word.IsSung ? 1f : Math.Clamp(word.Entrance * 1.15f, 0.05f, 1f);
                float endX = wx + widths[i] * drawFrac;
                float baseY = topY + h * 0.94f;
                int segs = Math.Max(6, (int)(widths[i] * drawFrac / 8f));
                float strokeW = Math.Clamp(win.FontSize * 0.068f, 3f, 6f);

                using var geo = c.Factory.CreatePathGeometry();
                using (var sink = geo.Open())
                {
                    sink.BeginFigure(new Vector2(wx, baseY), FigureBegin.Hollow);
                    for (int s = 1; s <= segs; s++)
                    {
                        float px = wx + (endX - wx) * (s / (float)segs);
                        float py = baseY + MathF.Sin(px * 0.14f + word.GlobalIndex) * 4.5f;
                        sink.AddLine(new Vector2(px, py));
                    }
                    sink.EndFigure(FigureEnd.Open);
                    sink.Close();
                }

                strokeBrush.Color = TextEffectHelper.ToColor4(accent, (word.IsActive ? 0.96f : 0.38f) * win.Alpha);
                c.DrawGeometry(geo, strokeBrush, strokeW, strokeStyle);
            }
        }
    }
}
