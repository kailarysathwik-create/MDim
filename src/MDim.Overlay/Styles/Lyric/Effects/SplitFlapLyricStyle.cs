using System.Numerics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>1. Split-flap: letter/cluster tiles flip vertically to reveal the exact sung character.</summary>
public sealed class SplitFlapLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-split-flap";
    public string DisplayName => "Split-flap";
    public string Description => "Letter tiles flip to the right character.";
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.Ascii;

    public void Render(in D2DRenderContext ctx)
    {
        if (!TextEffectHelper.TryBuildWindow(in ctx, out var win))
            return;

        var c = ctx.Canvas;
        var accent = TextEffectHelper.AlbumColor(ctx.Frame);
        using var fmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize,
            win.HasIndicScript ? FontWeight.Normal : FontWeight.Bold, TextAlignment.Center);

        var (xs, widths, totalW, h) = TextEffectHelper.MeasureWords(ctx.DWrite, fmt, win.Words);
        float startX = win.CenterX - totalW * 0.5f;
        float topY = win.CenterY - h * 0.5f;

        using var tileFill = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(new RgbColor(0x16, 0x10, 0x12), 0.94f * win.Alpha));
        using var tileBorder = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(accent, 0.58f * win.Alpha));
        using var hingeBrush = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirBlack, 0.85f * win.Alpha));
        using var textLit = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, win.Alpha));
        using var textDim = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, 0.34f * win.Alpha));

        for (int i = 0; i < win.Words.Length; i++)
        {
            var word = win.Words[i];
            float wx = startX + xs[i];
            var clusters = TextEffectHelper.SplitClusters(word.Text);
            if (clusters.Length == 0) continue;

            float slotW = Math.Max(win.FontSize * 0.58f, widths[i] / clusters.Length);
            float tileH = h * 0.96f;
            float tileY = topY + (h - tileH) * 0.5f;

            for (int k = 0; k < clusters.Length; k++)
            {
                float frac = (float)k / Math.Max(1, clusters.Length);
                float flip = word.IsSung ? 1f : (word.IsActive ? Math.Clamp((word.Entrance - frac * 0.38f) / 0.62f, 0f, 1f) : 0f);
                float scaleY = word.IsSung ? 1f : (word.IsActive ? MathF.Max(0.08f, MathF.Abs(MathF.Cos((1f - flip) * MathF.PI))) : 1f);

                float tx = wx + k * slotW;
                float midY = tileY + tileH * 0.5f;
                var prevT = c.Transform;
                c.Transform = Matrix3x2.CreateScale(1f, scaleY, new Vector2(tx + slotW * 0.5f, midY)) * prevT;

                var rr = new RoundedRectangle(new System.Drawing.RectangleF(tx + 2f, tileY, Math.Max(8f, slotW - 4f), tileH), 7f, 7f);
                c.FillRoundedRectangle(rr, tileFill);
                if (word.IsActive)
                    c.DrawRoundedRectangle(rr, tileBorder, 1.4f);

                string ch = (word.IsActive && flip < 0.45f) ? GetPlaceholder(k, word.GlobalIndex) : clusters[k];
                using var layout = ctx.DWrite.CreateTextLayout(ch, fmt, Math.Max(8f, slotW - 4f), tileH);
                c.DrawTextLayout(new Vector2(tx + 2f, tileY), layout, word.IsSung || word.IsActive ? textLit : textDim);
                c.DrawLine(new Vector2(tx + 3f, midY), new Vector2(tx + slotW - 3f, midY), hingeBrush, 1.4f);

                c.Transform = prevT;
            }
        }
    }

    private static string GetPlaceholder(int idx, int seed)
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        return chars[Math.Abs(idx * 7 + seed * 13) % chars.Length].ToString();
    }
}
