using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric;

/// <summary>
/// Terminal-style typing synced to word timing with a blinking cursor,
/// while previous lines scroll upward and dim out. Uses GlyphAtlas for ASCII lines
/// and falls back cleanly to DirectWrite for Indic / Unicode scripts.
/// </summary>
public sealed class AsciiTypeLyricStyle : ID2DLyricStyle
{
    public string Id => "ascii-type";
    public string DisplayName => "ASCII Type";
    public string Description => "Terminal typing with blinking cursor, past lines scroll up and dim.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.Ascii;

    private IDWriteTextFormat? _fallbackFormat;

    public void Render(in D2DRenderContext ctx)
    {
        var atlas = ctx.Atlas;
        var frame = ctx.Frame;
        if (atlas is null || !atlas.IsReady || frame.Lines is not { Count: > 0 } lines || frame.CurrentLineIndex < 0)
            return;

        EnsureFallback(ctx.DWrite, frame.ViewportHeight);

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        // Collect up to 4 most recent non-empty lines including current.
        var history = new List<(LyricLine Line, int Index)>(4);
        for (int i = frame.CurrentLineIndex; i >= 0 && history.Count < 4; i--)
        {
            if (!string.IsNullOrWhiteSpace(lines[i].Text) || i == frame.CurrentLineIndex)
                history.Add((lines[i], i));
        }
        history.Reverse();

        float scale = Math.Clamp(h / 640f, 1.0f, 2.0f) * Math.Clamp(frame.LyricSizeScale, 0.5f, 1.8f);
        float maxLen = Math.Max(8f, history.Max(x => x.Line.Text.Length));
        float fitScale = (w * 0.78f) / Math.Max(1f, (maxLen + 3f) * atlas.CellWidth * scale * 0.92f);
        if (fitScale < 1f) scale *= fitScale;
        else if (maxLen < 20f) scale *= Math.Min(1.32f, fitScale);

        var (driftX, driftY) = TextMotionHelper.AmbientDrift(frame.SongPositionSeconds, frame.SongTempoFactor, frame.MotionIntensity);
        float cw = atlas.CellWidth * scale * 0.92f;
        float ch = atlas.CellHeight * scale * 0.92f;
        float lineSpacing = ch * 1.52f;
        float anchorX = (frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f) - Math.Min(w * 0.38f, (maxLen + 2f) * cw * 0.5f) + driftX;
        float anchorY = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f) + frame.LyricVerticalPosition * (h * 0.34f) + driftY;

        bool cursorOn = ((int)(frame.ElapsedSeconds * 2.4) % 2) == 0;
        var promptColor = frame.Color1;

        float fishR = Math.Max(w * 0.44f, 340f);
        float fishK = frame.FisheyeIntensity;
        float fishCx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float fishCy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f) + frame.LyricVerticalPosition * (h * 0.34f);

        atlas.BeginBatch(ctx.Canvas, out var prevMode);
        try
        {
            for (int row = 0; row < history.Count; row++)
            {
                var (line, lineIdx) = history[row];
                int age = history.Count - 1 - row;
                bool isCurrent = age == 0;
                float y = anchorY - age * lineSpacing;
                float alpha = (isCurrent ? 0.96f : Math.Clamp(0.55f - age * 0.16f, 0.12f, 0.55f)) * Math.Clamp(frame.LyricOpacity, 0f, 1f);

                if (string.IsNullOrWhiteSpace(line.Text))
                    continue;

                string visible = isCurrent ? ComputeTypedText(line, frame.WordIndex, frame.WordProgress) : line.Text;
                string prefix = isCurrent ? "> " : "  ";

                if (IsAsciiOnly(line.Text))
                {
                    float x = anchorX;
                    for (int p = 0; p < prefix.Length; p++)
                    {
                        var (fx, fy, fs, _) = TextMotionHelper.ApplyFisheye(x, y, fishCx, fishCy, fishR, fishK);
                        atlas.DrawChar(ctx.Canvas, prefix[p], fx, fy, cw * fs, ch * fs,
                            new Color4(promptColor.Rf, promptColor.Gf, promptColor.Bf, alpha));
                        x += cw;
                    }

                    var txtCol = isCurrent ? RgbColor.Lerp(frame.Color0, RgbColor.White, 0.65f) : RgbColor.White;
                    for (int c = 0; c < visible.Length && x + cw < w * 0.92f; c++)
                    {
                        var (fx, fy, fs, _) = TextMotionHelper.ApplyFisheye(x, y, fishCx, fishCy, fishR, fishK);
                        atlas.DrawChar(ctx.Canvas, visible[c], fx, fy, cw * fs, ch * fs,
                            new Color4(txtCol.Rf, txtCol.Gf, txtCol.Bf, alpha));
                        x += cw;
                    }

                    if (isCurrent && cursorOn)
                    {
                        var (fx, fy, fs, _) = TextMotionHelper.ApplyFisheye(x, y, fishCx, fishCy, fishR, fishK);
                        var curCol = frame.Color0;
                        atlas.DrawChar(ctx.Canvas, '_', fx, fy, cw * fs, ch * fs,
                            new Color4(curCol.Rf, curCol.Gf, curCol.Bf, 0.98f * Math.Clamp(frame.LyricOpacity, 0f, 1f)));
                    }
                }
            }
        }
        finally
        {
            atlas.EndBatch(ctx.Canvas, prevMode);
        }

        // Render any non-ASCII (Telugu, Hindi, etc.) lines via bundled Ramabhadra/Mandali/Kalam.
        for (int row = 0; row < history.Count; row++)
        {
            var (line, _) = history[row];
            if (string.IsNullOrWhiteSpace(line.Text) || IsAsciiOnly(line.Text))
                continue;

            int age = history.Count - 1 - row;
            bool isCurrent = age == 0;
            float y = anchorY - age * lineSpacing;
            float alpha = isCurrent ? 0.96f : Math.Clamp(0.55f - age * 0.16f, 0.12f, 0.55f);
            string text = isCurrent
                ? $"> {ComputeTypedText(line, frame.WordIndex, frame.WordProgress)}{(cursorOn ? "_" : "")}"
                : $"  {line.Text}";

            string fam = ctx.Fonts?.PickFamilyForText(line.Text, isDisplay: isCurrent) ?? BundledFonts.TeluguBody;
            float size = Math.Clamp(h * 0.048f, 26f, 48f) * Math.Clamp(frame.LyricSizeScale, 0.6f, 1.6f);
            using var fmt = ctx.Fonts is not null
                ? ctx.Fonts.CreateFormat(fam, size, FontWeight.Normal, TextAlignment.Leading, ParagraphAlignment.Near, WordWrapping.Wrap)
                : _fallbackFormat!;

            var col = isCurrent ? RgbColor.Lerp(frame.Color0, RgbColor.White, 0.62f) : RgbColor.White;
            var rect = new Rect(anchorX, y, w * 0.76f, Math.Max(lineSpacing, size * 1.6f));
            using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.55f * alpha));
            using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(col.Rf, col.Gf, col.Bf, alpha));
            ctx.Canvas.DrawText(text, fmt, new Rect(rect.X, rect.Y + 2f, rect.Width, rect.Height), shadow);
            ctx.Canvas.DrawText(text, fmt, rect, brush);
        }
    }

    private static string ComputeTypedText(LyricLine line, int wordIdx, float wordProgress)
    {
        if (line.Words is not { Count: > 0 } words || wordIdx < 0)
            return wordIdx < 0 && line.Words is { Count: > 0 } ? string.Empty : line.Text;

        var sb = new System.Text.StringBuilder(line.Text.Length);
        for (int i = 0; i < words.Count && i <= wordIdx; i++)
        {
            string w = words[i].Text;
            if (i < wordIdx)
            {
                sb.Append(w);
            }
            else
            {
                // Slice cleanly on text element (grapheme cluster) boundaries so Indic scripts never break!
                var elements = System.Globalization.StringInfo.GetTextElementEnumerator(w);
                var list = new List<string>();
                while (elements.MoveNext())
                    list.Add(elements.GetTextElement());

                int take = Math.Clamp((int)MathF.Ceiling(list.Count * Math.Clamp(wordProgress, 0.1f, 1f)), 1, list.Count);
                for (int e = 0; e < take; e++)
                    sb.Append(list[e]);
            }
        }
        return sb.ToString();
    }

    private void EnsureFallback(IDWriteFactory dwrite, float h)
    {
        if (_fallbackFormat is not null)
            return;

        _fallbackFormat = dwrite.CreateTextFormat("Segoe UI", null, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, Math.Clamp(h * 0.036f, 20f, 34f), "");
        _fallbackFormat.TextAlignment = TextAlignment.Leading;
        _fallbackFormat.ParagraphAlignment = ParagraphAlignment.Near;
    }

    private static bool IsAsciiOnly(string s)
    {
        foreach (char c in s)
            if (c > 127) return false;
        return true;
    }
}
