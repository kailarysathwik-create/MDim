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
/// Active word forms out of falling monospace rain characters that lock into block letters
/// as the word is sung, then crumble downward. Powered by the pre-rendered GlyphAtlas.
/// Gracefully displays non-ASCII (e.g. Telugu/Hindi) words via DirectWrite.
/// </summary>
public sealed class AsciiRainLyricStyle : ID2DLyricStyle
{
    private const string RainChars = "01#@$%*+=:-<>[]/\\";

    public string Id => "ascii-rain";
    public string DisplayName => "ASCII Rain";
    public string Description => "Falling monospace characters lock into block letters, then crumble away.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.Ascii;

    private sealed class BlockPixel
    {
        public float TargetX;
        public float TargetY;
        public float SpawnOffsetY;
        public float Delay;
        public float CrumbleSpeed;
        public float DriftX;
        public char Glyph;
    }

    private int _cachedLineIdx = int.MinValue;
    private int _cachedWordIdx = int.MinValue;
    private string _cachedWord = string.Empty;
    private double _wordChangedAt;
    private readonly List<BlockPixel> _pixels = [];
    private readonly List<BlockPixel> _crumbling = [];
    private IDWriteTextFormat? _fallbackFormat;
    private IDWriteTextFormat? _contextFormat;

    public void Render(in D2DRenderContext ctx)
    {
        var atlas = ctx.Atlas;
        var frame = ctx.Frame;
        if (atlas is null || !atlas.IsReady || frame.CurrentLine is null)
            return;

        EnsureFormats(ctx.DWrite, frame.ViewportHeight);

        var line = frame.CurrentLine;
        if (string.IsNullOrWhiteSpace(line.Text))
            return;

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float dt = Math.Clamp(frame.DeltaSeconds, 0f, 0.1f);
        float sizeScale = Math.Clamp(frame.LyricSizeScale, 0.5f, 1.8f);
        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                   + frame.LyricVerticalPosition * (h * 0.34f);
        var (driftX, driftY) = TextMotionHelper.AmbientDrift(frame.SongPositionSeconds, frame.SongTempoFactor, frame.MotionIntensity);

        // Determine active word string.
        string activeWord = string.Empty;
        if (line.Words is { Count: > 0 } words && frame.WordIndex >= 0)
        {
            int idx = Math.Clamp(frame.WordIndex, 0, words.Count - 1);
            activeWord = words[idx].Text.Trim();
        }
        else
        {
            activeWord = line.Text.Trim();
        }

        bool isNewWord = frame.CurrentLineIndex != _cachedLineIdx ||
                         frame.WordIndex != _cachedWordIdx ||
                         !string.Equals(activeWord, _cachedWord, StringComparison.Ordinal);

        if (isNewWord)
        {
            // Promote previous locked pixels into crumbling rain.
            foreach (var p in _pixels)
            {
                if (_crumbling.Count < 420)
                    _crumbling.Add(p);
            }
            _pixels.Clear();

            _cachedLineIdx = frame.CurrentLineIndex;
            _cachedWordIdx = frame.WordIndex;
            _cachedWord = activeWord;
            _wordChangedAt = frame.ElapsedSeconds;

            if (activeWord.Length > 0 && IsAsciiOnly(activeWord))
                BuildBlockPixels(activeWord, w, h, atlas, frame);
        }

        // Advance and draw crumbling pixels.
        float cw = atlas.CellWidth * 0.78f;
        float ch = atlas.CellHeight * 0.78f;

        atlas.BeginBatch(ctx.Canvas, out var prevMode);
        try
        {
            for (int i = _crumbling.Count - 1; i >= 0; i--)
            {
                var p = _crumbling[i];
                p.TargetY += p.CrumbleSpeed * dt;
                p.TargetX += p.DriftX * dt;
                p.CrumbleSpeed += 260f * dt;

                float alpha = Math.Clamp(1f - (p.TargetY - h * 0.68f) / (h * 0.30f), 0f, 0.65f);
                if (alpha <= 0.02f || p.TargetY > h + 20f)
                {
                    _crumbling.RemoveAt(i);
                    continue;
                }

                var col = frame.Color1;
                atlas.DrawChar(ctx.Canvas, p.Glyph, p.TargetX, p.TargetY, cw, ch, new Color4(col.Rf, col.Gf, col.Bf, alpha));
            }

            // Draw forming/locked block letters for active word.
            if (_pixels.Count > 0)
            {
                float age = (float)Math.Max(0.0, frame.ElapsedSeconds - _wordChangedAt);
                float prog = Math.Clamp(frame.WordProgress, 0f, 1f);
                foreach (var p in _pixels)
                {
                    float localT = Math.Clamp((age + prog * 0.22f - p.Delay) / 0.26f, 0f, 1f);
                    float ease = 1f - MathF.Pow(1f - localT, 3f);
                    float y = p.TargetY - (1f - ease) * p.SpawnOffsetY + driftY;
                    bool locked = localT >= 0.99f;

                    char glyph = locked ? p.Glyph : RainChars[(int)((frame.ElapsedSeconds * 18 + p.TargetX) % RainChars.Length)];
                    var col = locked
                        ? RgbColor.Lerp(frame.Color0, RgbColor.White, 0.52f)
                        : frame.Color0;
                    float alpha = locked ? 0.96f : (0.35f + 0.55f * ease);
                    atlas.DrawChar(ctx.Canvas, glyph, p.TargetX + driftX, y, cw, ch, new Color4(col.Rf, col.Gf, col.Bf, alpha));
                }
            }
        }
        finally
        {
            atlas.EndBatch(ctx.Canvas, prevMode);
        }

        // Small crisp context line underneath using bundled OFL font (Mandali/Kalam/JetBrains Mono).
        {
            string ctxFam = ctx.Fonts?.PickFamilyForText(line.Text, isDisplay: false) ?? BundledFonts.AsciiMono;
            float ctxSize = Math.Clamp(h * 0.032f, 18f, 28f) * Math.Clamp(sizeScale * 0.92f, 0.7f, 1.4f);
            using var ctxFmt = ctx.Fonts is not null
                ? ctx.Fonts.CreateFormat(ctxFam, ctxSize, FontWeight.Medium, TextAlignment.Center, ParagraphAlignment.Near, WordWrapping.Wrap)
                : _contextFormat!;
            float ctxY = Math.Min(h - 90f, cy + h * 0.16f + driftY * 0.4f);
            var rect = new Rect(cx - w * 0.39f + driftX * 0.4f, ctxY, w * 0.78f, 80f);
            using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.62f));
            using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.72f));
            ctx.Canvas.DrawText(line.Text, ctxFmt, new Rect(rect.X, rect.Y + 2f, rect.Width, rect.Height), shadow);
            ctx.Canvas.DrawText(line.Text, ctxFmt, rect, brush);
        }

        // Non-ASCII (Telugu/Hindi) display using bundled Ramabhadra / Kalam.
        if (activeWord.Length > 0 && !IsAsciiOnly(activeWord))
        {
            string fbFam = ctx.Fonts?.PickFamilyForText(activeWord, isDisplay: true) ?? BundledFonts.TeluguDisplay;
            float fbSize = Math.Clamp(h * 0.098f, 46f, 96f) * sizeScale;
            using var fbFmt = ctx.Fonts is not null
                ? ctx.Fonts.CreateFormat(fbFam, fbSize, FontWeight.Normal, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.NoWrap)
                : _fallbackFormat!;
            var rect = new Rect(cx - w * 0.40f + driftX, cy - fbSize * 0.90f + driftY, w * 0.80f, fbSize * 1.80f);
            var c = RgbColor.Lerp(frame.Color0, RgbColor.White, 0.45f);
            using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.65f));
            using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(c.Rf, c.Gf, c.Bf, 0.98f));
            ctx.Canvas.DrawText(activeWord, fbFmt, new Rect(rect.X, rect.Y + 3f, rect.Width, rect.Height), shadow);
            ctx.Canvas.DrawText(activeWord, fbFmt, rect, brush);
        }
    }

    private void BuildBlockPixels(string word, float w, float h, GlyphAtlas atlas, in StyleFrameContext frame)
    {
        string upper = word.ToUpperInvariant();
        if (upper.Length > 14)
            upper = upper[..14];

        float cw = atlas.CellWidth * 0.78f;
        float ch = atlas.CellHeight * 0.78f;
        float stepX = cw * 0.92f;
        float stepY = ch * 0.88f;
        float glyphW = 6f * stepX;
        float totalW = upper.Length * glyphW - stepX;

        // Auto-fit and scale cleanly inside 76% of the monitor work area width, honoring LyricSizeScale.
        float maxW = w * 0.80f;
        float sizeScale = Math.Clamp(frame.LyricSizeScale, 0.5f, 1.8f);
        float scale = (totalW > maxW ? maxW / totalW : Math.Min(1.90f, (maxW * 0.66f) / Math.Max(1f, totalW))) * sizeScale;
        stepX *= scale;
        stepY *= scale;
        glyphW = 6f * stepX;
        totalW = upper.Length * glyphW - stepX;

        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f) + frame.LyricVerticalPosition * (h * 0.34f);
        float startX = cx - totalW * 0.5f;
        float startY = cy - (7f * stepY) * 0.5f;
        var rng = Random.Shared;

        for (int ci = 0; ci < upper.Length; ci++)
        {
            byte[] rows = GetGlyphRows(upper[ci]);
            float gx = startX + ci * glyphW;
            for (int r = 0; r < rows.Length; r++)
            {
                byte bits = rows[r];
                for (int c = 0; c < 5; c++)
                {
                    if ((bits & (1 << (4 - c))) == 0)
                        continue;

                    _pixels.Add(new BlockPixel
                    {
                        TargetX = gx + c * stepX,
                        TargetY = startY + r * stepY,
                        SpawnOffsetY = 90f + rng.NextSingle() * 170f,
                        Delay = (ci * 0.025f) + rng.NextSingle() * 0.09f,
                        CrumbleSpeed = 80f + rng.NextSingle() * 140f,
                        DriftX = (rng.NextSingle() - 0.5f) * 32f,
                        Glyph = RainChars[rng.Next(RainChars.Length)]
                    });
                }
            }
        }
    }

    private void EnsureFormats(IDWriteFactory dwrite, float h)
    {
        if (_fallbackFormat is not null && _contextFormat is not null)
            return;

        _fallbackFormat = dwrite.CreateTextFormat("Segoe UI", null, FontWeight.Bold, FontStyle.Normal, FontStretch.Normal, Math.Clamp(h * 0.075f, 36f, 72f), "");
        _fallbackFormat.TextAlignment = TextAlignment.Center;
        _fallbackFormat.ParagraphAlignment = ParagraphAlignment.Center;

        _contextFormat = dwrite.CreateTextFormat("Cascadia Mono", null, FontWeight.Medium, FontStyle.Normal, FontStretch.Normal, Math.Clamp(h * 0.026f, 15f, 24f), "");
        _contextFormat.TextAlignment = TextAlignment.Center;
        _contextFormat.ParagraphAlignment = ParagraphAlignment.Near;
    }

    private static bool IsAsciiOnly(string s)
    {
        foreach (char c in s)
            if (c > 127) return false;
        return true;
    }

    private static byte[] GetGlyphRows(char ch) => ch switch
    {
        'A' => [0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11],
        'B' => [0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E],
        'C' => [0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E],
        'D' => [0x1C, 0x12, 0x11, 0x11, 0x11, 0x12, 0x1C],
        'E' => [0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F],
        'F' => [0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10],
        'G' => [0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0F],
        'H' => [0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11],
        'I' => [0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E],
        'J' => [0x07, 0x02, 0x02, 0x02, 0x12, 0x12, 0x0C],
        'K' => [0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11],
        'L' => [0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F],
        'M' => [0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11],
        'N' => [0x11, 0x19, 0x15, 0x13, 0x11, 0x11, 0x11],
        'O' => [0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E],
        'P' => [0x1E, 0x11, 0x11, 0x1E, 0x10, 0x10, 0x10],
        'Q' => [0x0E, 0x11, 0x11, 0x11, 0x15, 0x12, 0x0D],
        'R' => [0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11],
        'S' => [0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E],
        'T' => [0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04],
        'U' => [0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E],
        'V' => [0x11, 0x11, 0x11, 0x11, 0x11, 0x0A, 0x04],
        'W' => [0x11, 0x11, 0x11, 0x15, 0x15, 0x1B, 0x11],
        'X' => [0x11, 0x11, 0x0A, 0x04, 0x0A, 0x11, 0x11],
        'Y' => [0x11, 0x11, 0x0A, 0x04, 0x04, 0x04, 0x04],
        'Z' => [0x1F, 0x01, 0x02, 0x04, 0x08, 0x10, 0x1F],
        '0' => [0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E],
        '1' => [0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E],
        '2' => [0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F],
        '3' => [0x1F, 0x02, 0x04, 0x02, 0x01, 0x11, 0x0E],
        '4' => [0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02],
        '5' => [0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E],
        '6' => [0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E],
        '7' => [0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08],
        '8' => [0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E],
        '9' => [0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C],
        '!' => [0x04, 0x04, 0x04, 0x04, 0x04, 0x00, 0x04],
        '?' => [0x0E, 0x11, 0x01, 0x02, 0x04, 0x00, 0x04],
        '-' => [0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00],
        '\'' => [0x04, 0x04, 0x08, 0x00, 0x00, 0x00, 0x00],
        _ => [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]
    };
}
