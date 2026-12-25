using System.Globalization;
using System.Numerics;
using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace MDim.Overlay.Styles.Lyric.Effects;

public readonly record struct EffectWordSlot(
    string Text,
    int GlobalIndex,
    double StartTime,
    double EndTime,
    double Duration,
    double Elapsed,
    float Progress,
    float Entrance,
    bool IsActive,
    bool IsSung);

public readonly record struct EffectWordWindow(
    EffectWordSlot[] Words,
    int ActiveLocalIndex,
    string PrevWordText,
    string FullText,
    string FontFamily,
    float FontSize,
    float CenterX,
    float CenterY,
    float MaxWidth,
    float Alpha,
    bool HasIndicScript);

/// <summary>
/// Shared helper for all 18 word-timestamped 1–3 word text effects:
/// - Noir Red theme constants (#060404, #FF1F35, #F3EDE6) + live album cover accent.
/// - Safe Unicode text-cluster splitting (keeps Telugu, Hindi, and combining marks intact).
/// - Guarantees word entrances complete within 150 ms in fast songs.
/// - Caps flashing frequency to &lt;= 3 Hz for photosensitive safety.
/// - Uses native refresh sync (60 fps / 120 fps automatically via Present(syncInterval: 1)).
/// </summary>
public static class TextEffectHelper
{
    public static readonly RgbColor NoirBlack = new(0x06, 0x04, 0x04);
    public static readonly RgbColor NoirRed = new(0xFF, 0x1F, 0x35);
    public static readonly RgbColor NoirWhite = new(0xF3, 0xED, 0xE6);

    public static Color4 ToColor4(RgbColor c, float alpha = 1f) =>
        new(c.Rf, c.Gf, c.Bf, Math.Clamp(alpha, 0f, 1f));

    public static RgbColor AlbumColor(StyleFrameContext frame) =>
        frame.Color0;

    public static bool ContainsIndic(string text)
    {
        foreach (char c in text)
        {
            if ((c >= '\u0900' && c <= '\u097F') || (c >= '\u0C00' && c <= '\u0C7F'))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Splits any string into whole grapheme clusters so Telugu/Hindi ligatures and combining
    /// marks are never separated during per-character animations.
    /// </summary>
    public static string[] SplitClusters(string text)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var list = new List<string>(text.Length);
        var e = StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext())
        {
            if (e.Current is string s && s.Length > 0)
                list.Add(s);
        }
        return list.ToArray();
    }

    /// <summary>
    /// Ensures entrances complete within 150 ms on fast words (and stay snappy on slow notes).
    /// </summary>
    public static float ComputeEntrance(double elapsedSinceWordStart, double wordDuration)
    {
        if (elapsedSinceWordStart <= 0)
            return 0f;

        double maxEntrance = wordDuration < 0.65 ? 0.15 : 0.24;
        double dur = Math.Clamp(wordDuration * 0.42, 0.055, maxEntrance);
        float t = Math.Clamp((float)(elapsedSinceWordStart / dur), 0f, 1f);
        return 1f - MathF.Pow(1f - t, 3f);
    }

    /// <summary>
    /// Deterministic step index capped at maxHz (&lt;= 3 Hz) to prevent rapid flashing.
    /// </summary>
    public static int SafeFlashTick(double timeSeconds, double maxHz = 3.0)
    {
        double clampedHz = Math.Clamp(maxHz, 0.5, 3.0);
        return (int)Math.Floor(Math.Max(0.0, timeSeconds) * clampedHz);
    }

    public static bool TryBuildWindow(in D2DRenderContext ctx, out EffectWordWindow window, int maxWords = 3)
    {
        window = default;
        var frame = ctx.Frame;
        var line = frame.CurrentLine;
        if (line is null || string.IsNullOrWhiteSpace(line.Text))
            return false;

        double songPos = frame.SongPositionSeconds;
        var lineWords = line.Words;
        if (lineWords is null || lineWords.Count == 0)
        {
            string[] tokens = line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
                return false;

            double lStart = line.Time;
            double lEnd = line.EndTime ?? (lStart + Math.Max(2.0, tokens.Length * 0.45));
            double per = (lEnd - lStart) / tokens.Length;
            var synthetic = new List<LyricWord>(tokens.Length);
            for (int i = 0; i < tokens.Length; i++)
                synthetic.Add(new LyricWord(lStart + i * per, tokens[i], lStart + (i + 1) * per));
            lineWords = synthetic;
        }

        int activeIdx = Math.Clamp(frame.WordIndex, 0, lineWords.Count - 1);
        int windowSize = Math.Clamp(maxWords, 1, 3);
        int groupStart = (activeIdx / windowSize) * windowSize;
        int groupEnd = Math.Min(lineWords.Count, groupStart + windowSize);
        int count = groupEnd - groupStart;
        if (count <= 0)
            return false;

        var slots = new EffectWordSlot[count];
        for (int i = 0; i < count; i++)
        {
            int gIdx = groupStart + i;
            var w = lineWords[gIdx];
            double wStart = w.Time;
            double wEnd = w.EndTime ?? (gIdx + 1 < lineWords.Count ? lineWords[gIdx + 1].Time : wStart + 0.48);
            double wDur = Math.Max(0.10, wEnd - wStart);
            double elapsed = songPos - wStart;
            float prog = Math.Clamp((float)(elapsed / wDur), 0f, 1f);
            float ent = gIdx < activeIdx ? 1f : (gIdx == activeIdx ? ComputeEntrance(elapsed, wDur) : 0f);
            slots[i] = new EffectWordSlot(
                Text: w.Text,
                GlobalIndex: gIdx,
                StartTime: wStart,
                EndTime: wEnd,
                Duration: wDur,
                Elapsed: elapsed,
                Progress: prog,
                Entrance: ent,
                IsActive: gIdx == activeIdx,
                IsSung: gIdx < activeIdx);
        }

        string prevWord = activeIdx > 0 ? lineWords[activeIdx - 1].Text : string.Empty;
        string full = string.Join(' ', slots.Select(s => s.Text));
        bool indic = ContainsIndic(full);
        string family = ctx.Fonts?.PickFamilyForText(full, isDisplay: true, preferHandwriting: false) ?? "Segoe UI";

        float vw = frame.ViewportWidth;
        float vh = frame.ViewportHeight;
        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : vw * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : vh * 0.5f)
                   + frame.LyricVerticalPosition * (vh * 0.34f);
        float maxW = Math.Max(220f, vw * 0.78f);

        float baseSize = Math.Clamp(Math.Min(vw, vh) * 0.088f, 44f, 108f) * Math.Clamp(frame.LyricSizeScale, 0.65f, 1.8f);
        // Auto-fit phrase inside maxW so nothing ever clips
        float fittedSize = FitFontSize(ctx.DWrite, ctx.Fonts, family, full, baseSize, maxW, indic ? FontWeight.Normal : FontWeight.Bold);

        float alpha = Math.Clamp(frame.LyricOpacity, 0f, 1f);
        if (line.EndTime.HasValue && songPos > line.EndTime.Value + 0.15)
        {
            float outFade = 1f - Math.Clamp((float)((songPos - (line.EndTime.Value + 0.15)) / 0.45), 0f, 1f);
            alpha *= outFade;
        }
        if (alpha <= 0.01f)
            return false;

        window = new EffectWordWindow(
            Words: slots,
            ActiveLocalIndex: activeIdx - groupStart,
            PrevWordText: prevWord,
            FullText: full,
            FontFamily: family,
            FontSize: fittedSize,
            CenterX: cx,
            CenterY: cy,
            MaxWidth: maxW,
            Alpha: alpha,
            HasIndicScript: indic);
        return true;
    }

    public static IDWriteTextFormat CreateFormat(
        IDWriteFactory dwrite,
        BundledFonts? fonts,
        string family,
        float fontSize,
        FontWeight weight = FontWeight.Bold,
        TextAlignment align = TextAlignment.Center)
    {
        if (fonts is not null && fonts.HasFamily(family))
            return fonts.CreateFormat(family, fontSize, weight, align, ParagraphAlignment.Center, WordWrapping.NoWrap);

        var fmt = dwrite.CreateTextFormat(family, null, weight, FontStyle.Normal, FontStretch.Normal, fontSize, "");
        fmt.TextAlignment = align;
        fmt.ParagraphAlignment = ParagraphAlignment.Center;
        fmt.WordWrapping = WordWrapping.NoWrap;
        return fmt;
    }

    public static float FitFontSize(
        IDWriteFactory dwrite,
        BundledFonts? fonts,
        string family,
        string text,
        float desiredSize,
        float maxWidth,
        FontWeight weight)
    {
        float size = desiredSize;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            using var fmt = CreateFormat(dwrite, fonts, family, size, weight, TextAlignment.Leading);
            using var layout = dwrite.CreateTextLayout(text, fmt, maxWidth * 4f, size * 2.2f);
            float w = layout.Metrics.WidthIncludingTrailingWhitespace;
            if (w <= maxWidth || size <= 24f)
                break;
            size = Math.Max(24f, size * (maxWidth / Math.Max(1f, w)) * 0.94f);
        }
        return size;
    }

    public static (float[] Xs, float[] Widths, float TotalWidth, float Height) MeasureWords(
        IDWriteFactory dwrite,
        IDWriteTextFormat fmt,
        EffectWordSlot[] words)
    {
        var widths = new float[words.Length];
        float spaceW;
        using (var spLayout = dwrite.CreateTextLayout(" ", fmt, 400f, 200f))
            spaceW = Math.Max(fmt.FontSize * 0.28f, spLayout.Metrics.WidthIncludingTrailingWhitespace);

        float total = 0f;
        float maxH = fmt.FontSize * 1.2f;
        for (int i = 0; i < words.Length; i++)
        {
            using var l = dwrite.CreateTextLayout(words[i].Text, fmt, 2400f, 400f);
            widths[i] = l.Metrics.Width;
            maxH = Math.Max(maxH, l.Metrics.Height);
            total += widths[i];
            if (i < words.Length - 1) total += spaceW;
        }

        var xs = new float[words.Length];
        float cursor = 0f;
        for (int i = 0; i < words.Length; i++)
        {
            xs[i] = cursor;
            cursor += widths[i] + spaceW;
        }
        return (xs, widths, total, maxH);
    }

    public static void DrawWordWithShadow(
        ID2D1DeviceContext c,
        IDWriteFactory dwrite,
        IDWriteTextFormat fmt,
        string text,
        float x,
        float y,
        float width,
        float height,
        Color4 color,
        float shadowAlpha = 0.65f)
    {
        using var layout = dwrite.CreateTextLayout(text, fmt, Math.Max(1f, width + 80f), Math.Max(1f, height + 20f));
        if (shadowAlpha > 0.01f)
        {
            using var shadow = c.CreateSolidColorBrush(ToColor4(NoirBlack, shadowAlpha * color.A));
            c.DrawTextLayout(new Vector2(x + 2.5f, y + 3.5f), layout, shadow, DrawTextOptions.None);
        }
        using var brush = c.CreateSolidColorBrush(color);
        c.DrawTextLayout(new Vector2(x, y), layout, brush, DrawTextOptions.None);
    }
}
