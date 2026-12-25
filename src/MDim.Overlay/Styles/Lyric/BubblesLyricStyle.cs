using System.Numerics;
using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric;

/// <summary>
/// Each lyric line arrives as a frosted dark rounded bubble anchored lower-left/center,
/// while older lines drift upward and fade gracefully.
/// </summary>
public sealed class BubblesLyricStyle : ID2DLyricStyle
{
    public string Id => "bubbles";
    public string DisplayName => "Bubbles";
    public string Description => "Each line arrives as a glowing chat bubble; older ones drift up and fade.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;

    private IDWriteTextFormat? _format;
    private float _lastHeight;
    private int _lastLineIndex = int.MinValue;
    private double _lineEnteredAt;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        if (frame.Lines is not { Count: > 0 } lines || frame.CurrentLineIndex < 0)
            return;

        EnsureFormat(ctx.DWrite, frame.ViewportHeight);
        if (_format is null)
            return;

        if (frame.CurrentLineIndex != _lastLineIndex)
        {
            _lastLineIndex = frame.CurrentLineIndex;
            _lineEnteredAt = frame.ElapsedSeconds;
        }

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float maxBubbleW = Math.Min(w * 0.76f, 940f);
        var (driftX, driftY) = TextMotionHelper.AmbientDrift(frame.SongPositionSeconds, frame.SongTempoFactor, frame.MotionIntensity);
        float centerX = (frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f) + driftX;
        float bottomY = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                        + h * 0.14f + frame.LyricVerticalPosition * (h * 0.34f) + driftY;

        float enterAge = (float)Math.Max(0.0, frame.ElapsedSeconds - _lineEnteredAt);
        float enterT = Math.Clamp(enterAge / 0.30f, 0f, 1f);
        float ease = 1f - MathF.Pow(1f - enterT, 3f);

        var shown = new List<(LyricLine Line, int Index)>(5);
        for (int i = frame.CurrentLineIndex; i >= 0 && shown.Count < 5; i--)
        {
            if (!string.IsNullOrWhiteSpace(lines[i].Text) || i == frame.CurrentLineIndex)
                shown.Add((lines[i], i));
        }

        float cursorY = bottomY;
        const float padX = 22f;
        const float padY = 12f;
        const float gap = 12f;

        for (int k = 0; k < shown.Count; k++)
        {
            var (line, lineIdx) = shown[k];
            bool isCurrent = k == 0;
            float fade = (isCurrent ? 1f : Math.Clamp(0.68f - (k - 1) * 0.20f, 0.10f, 0.68f)) * Math.Clamp(frame.LyricOpacity, 0f, 1f);
            if (fade <= 0.005f) continue;

            string displayText = string.IsNullOrWhiteSpace(line.Text) ? "•••" : line.Text;
            if (isCurrent && !string.IsNullOrWhiteSpace(line.Text) && line.Words is { Count: > 0 } && frame.WordIndex >= 0)
            {
                int count = Math.Clamp(frame.WordIndex + 1, 1, line.Words.Count);
                displayText = string.Join("", line.Words.Take(count).Select(wd => wd.Text)).TrimEnd();
            }

            string fam = ctx.Fonts?.PickFamilyForText(displayText, isDisplay: false) ?? BundledFonts.DisplayLatin;
            float baseSize = Math.Clamp(h * 0.046f, 26f, 46f) * Math.Clamp(frame.LyricSizeScale, 0.5f, 1.8f);
            float size = displayText.Length <= 14 ? baseSize * 1.14f : (displayText.Length > 42 ? baseSize * 0.88f : baseSize);
            using var fmt = ctx.Fonts is not null
                ? ctx.Fonts.CreateFormat(fam, size, FontWeight.SemiBold, TextAlignment.Leading, ParagraphAlignment.Near, WordWrapping.Wrap)
                : _format;
            using var layout = ctx.DWrite.CreateTextLayout(displayText, fmt, maxBubbleW - padX * 2f, 220f);
            var metrics = layout.Metrics;
            float bw = Math.Max(68f, metrics.WidthIncludingTrailingWhitespace + padX * 2f);
            float bh = Math.Max(40f, metrics.Height + padY * 2f);

            float slideOffset = isCurrent ? (1f - ease) * 20f : 0f;
            float popScale = isCurrent ? 0.96f + ease * 0.04f : 1f;
            float top = cursorY - bh + slideOffset;
            float left = centerX - bw * 0.5f + ((lineIdx % 2 == 0) ? -12f : 12f);

            var rect = new RoundedRectangle(new System.Drawing.RectangleF(left, top, bw, bh), 20f, 20f);
            var shadowRect = new RoundedRectangle(new System.Drawing.RectangleF(left, top + 4f, bw, bh), 20f, 20f);
            var accent = (lineIdx % 2 == 0) ? frame.Color0 : frame.Color1;

            var (_, _, fishScale, fishTilt) = TextMotionHelper.ApplyFisheye(left + bw * 0.5f, top + bh * 0.5f, centerX, bottomY - bh * 0.5f, Math.Max(h * 0.42f, 260f), frame.FisheyeIntensity);
            float totalBubbleScale = popScale * fishScale;
            var savedT = ctx.Canvas.Transform;
            if (Math.Abs(totalBubbleScale - 1f) > 0.001f || Math.Abs(fishTilt) > 0.001f)
                ctx.Canvas.Transform = Matrix3x2.CreateRotation(fishTilt, new Vector2(left + bw * 0.5f, top + bh * 0.5f)) *
                                       Matrix3x2.CreateScale(totalBubbleScale, totalBubbleScale, new Vector2(left + bw * 0.5f, top + bh * 0.5f)) * savedT;

            try
            {
                // Soft drop shadow behind bubble
                using var shBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.36f * fade));
                ctx.Canvas.FillRoundedRectangle(shadowRect, shBrush);

                // Soft dark glass bubble fill
                float fillAlpha = (isCurrent ? 0.80f : 0.48f) * fade;
                var bg = isCurrent
                    ? new Color4(0.07f + accent.Rf * 0.09f, 0.06f + accent.Gf * 0.09f, 0.09f + accent.Bf * 0.09f, fillAlpha)
                    : new Color4(0.06f, 0.06f, 0.08f, fillAlpha);
                using var bgBrush = ctx.Canvas.CreateSolidColorBrush(bg);
                ctx.Canvas.FillRoundedRectangle(rect, bgBrush);

                // Crisp accent border on active bubble, faint border on older bubbles
                using var borderBrush = ctx.Canvas.CreateSolidColorBrush(
                    isCurrent
                        ? new Color4(accent.Rf, accent.Gf, accent.Bf, 0.72f * fade)
                        : new Color4(1f, 1f, 1f, 0.14f * fade));
                ctx.Canvas.DrawRoundedRectangle(rect, borderBrush, isCurrent ? 1.8f : 1.0f);

                // Text
                var txtCol = isCurrent ? RgbColor.White : new RgbColor(220, 218, 226);
                using var txtBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(txtCol.Rf, txtCol.Gf, txtCol.Bf, (isCurrent ? 0.98f : 0.85f) * fade));
                ctx.Canvas.DrawTextLayout(new Vector2(left + padX, top + padY), layout, txtBrush, DrawTextOptions.None);
            }
            finally
            {
                ctx.Canvas.Transform = savedT;
            }

            cursorY = top - gap - slideOffset;
            if (cursorY < h * 0.12f)
                break;
        }
    }

    private void EnsureFormat(IDWriteFactory dwrite, float h)
    {
        if (_format is not null && Math.Abs(_lastHeight - h) < 2f)
            return;

        _format?.Dispose();
        _lastHeight = h;

        float size = Math.Clamp(h * 0.036f, 20f, 32f);
        _format = dwrite.CreateTextFormat("Segoe UI", null, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, size, "");
        _format.TextAlignment = TextAlignment.Leading;
        _format.ParagraphAlignment = ParagraphAlignment.Near;
        _format.WordWrapping = WordWrapping.Wrap;
    }
}
