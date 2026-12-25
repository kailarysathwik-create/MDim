using System.Numerics;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.DirectWrite;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>18. Strike and replace: previous word is struck through while the new word drops cleanly in.</summary>
public sealed class StrikeReplaceLyricStyle : ID2DLyricStyle
{
    public string Id => "fx-strike-replace";
    public string DisplayName => "Strike and replace";
    public string Description => "Previous word is struck through, the new one drops in.";

    public void Render(in D2DRenderContext ctx)
    {
        if (!TextEffectHelper.TryBuildWindow(in ctx, out var win, maxWords: 1))
            return;

        var c = ctx.Canvas;
        var accent = TextEffectHelper.AlbumColor(ctx.Frame);
        var active = win.Words[win.ActiveLocalIndex];

        using var fmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, win.FontSize * 1.05f,
            win.HasIndicScript ? FontWeight.Normal : FontWeight.ExtraBold, TextAlignment.Center);

        float boxW = win.MaxWidth;
        float boxH = win.FontSize * 1.4f;
        float bx = win.CenterX - boxW * 0.5f;

        if (!string.IsNullOrEmpty(win.PrevWordText))
        {
            float prevSize = win.FontSize * 0.72f;
            using var pFmt = TextEffectHelper.CreateFormat(ctx.DWrite, ctx.Fonts, win.FontFamily, prevSize,
                win.HasIndicScript ? FontWeight.Normal : FontWeight.SemiBold, TextAlignment.Center);
            using var pLayout = ctx.DWrite.CreateTextLayout(win.PrevWordText, pFmt, boxW, prevSize * 1.4f);
            float pw = pLayout.Metrics.Width;
            float py = win.CenterY - win.FontSize * 1.05f;
            float px = win.CenterX - boxW * 0.5f;

            using var prevBrush = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirWhite, 0.36f * win.Alpha));
            c.DrawTextLayout(new Vector2(px, py), pLayout, prevBrush);

            float strikeFrac = Math.Clamp(active.Entrance * 1.35f, 0f, 1f);
            float lineL = win.CenterX - pw * 0.54f;
            float lineR = lineL + pw * 1.08f * strikeFrac;
            float lineY = py + prevSize * 0.70f;
            using var strikeBrush = c.CreateSolidColorBrush(TextEffectHelper.ToColor4(TextEffectHelper.NoirRed, 0.94f * win.Alpha));
            c.DrawLine(new Vector2(lineL, lineY), new Vector2(lineR, lineY), strikeBrush, Math.Max(3f, prevSize * 0.08f));
        }

        float dropY = win.CenterY - boxH * 0.42f - (1f - active.Entrance) * win.FontSize * 0.75f;
        TextEffectHelper.DrawWordWithShadow(c, ctx.DWrite, fmt, active.Text, bx, dropY, boxW, boxH,
            TextEffectHelper.ToColor4(accent, active.Entrance * win.Alpha));
    }
}
