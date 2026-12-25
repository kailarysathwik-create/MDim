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
/// Active word forms out of falling monospace rain characters that lock into crisp block letters
/// timed to the song's word progress, then crumble downward and fade cleanly.
/// Gracefully displays non-ASCII (Telugu/Hindi) words via bundled OFL fonts.
/// </summary>
public sealed class AsciiRainLyricStyle : ID2DLyricStyle, IDisposable
{
    private const string RainChars = "01#@$%*+=:-<>[]/\\";

    public string Id => "ascii-rain";
    public string DisplayName => "ASCII Rain";
    public string Description => "Falling monospace characters lock into block letters timed to the song, then crumble away.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.Ascii;

    private sealed class BlockPixel
    {
        public float TargetX;
        public float TargetY;
        public float SpawnOffsetY;
        public float DelayFraction;
        public float CrumbleSpeed;
        public float DriftX;
        public float CellW;
        public float CellH;
        public float Age;
        public char Glyph;
    }

    private int _cachedLineIdx = int.MinValue;
    private int _cachedWordIdx = int.MinValue;
    private string _cachedWord = string.Empty;
    private float _cachedSizeScale;
    private float _cachedVertPos;
    private float _cachedW;
    private float _cachedH;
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

        float opacity = Math.Clamp(frame.LyricOpacity, 0f, 1f);
        if (opacity <= 0.005f)
            return;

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

        string activeWord;
        if (line.Words is { Count: > 0 } words && frame.WordIndex >= 0)
        {
            int idx = Math.Clamp(frame.WordIndex, 0, words.Count - 1);
            activeWord = words[idx].Text.Trim();
        }
        else
        {
            activeWord = line.Text.Trim();
        }

        bool layoutChanged = Math.Abs(w - _cachedW) > 1f ||
                             Math.Abs(h - _cachedH) > 1f ||
                             Math.Abs(sizeScale - _cachedSizeScale) > 0.01f ||
                             Math.Abs(frame.LyricVerticalPosition - _cachedVertPos) > 0.01f;

        bool isNewWord = frame.CurrentLineIndex != _cachedLineIdx ||
                         frame.WordIndex != _cachedWordIdx ||
                         !string.Equals(activeWord, _cachedWord, StringComparison.Ordinal) ||
                         layoutChanged;

        if (isNewWord)
        {
            if (!layoutChanged)
            {
                foreach (var p in _pixels)
                {
                    p.Age = 0f;
                    if (_crumbling.Count < 420)
                        _crumbling.Add(p);
                }
            }
            _pixels.Clear();

            _cachedLineIdx = frame.CurrentLineIndex;
            _cachedWordIdx = frame.WordIndex;
            _cachedWord = activeWord;
            _cachedW = w;
            _cachedH = h;
            _cachedSizeScale = sizeScale;
            _cachedVertPos = frame.LyricVerticalPosition;

            if (activeWord.Length > 0 && IsAsciiOnly(activeWord))
                BuildBlockPixels(activeWord, w, cx, cy, sizeScale, atlas);
        }

        // Subtle dark halo + corner bracket outline hugging the active ASCII block word so every letter pops cleanly.
        if (_pixels.Count > 0)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (var p in _pixels)
            {
                if (p.TargetX < minX) minX = p.TargetX;
                if (p.TargetY < minY) minY = p.TargetY;
                if (p.TargetX + p.CellW > maxX) maxX = p.TargetX + p.CellW;
                if (p.TargetY + p.CellH > maxY) maxY = p.TargetY + p.CellH;
            }

            float padX = 22f;
            float padY = 18f;
            float bx = minX - padX + driftX;
            float by = minY - padY + driftY;
            float bw = (maxX - minX) + padX * 2f;
            float bh = (maxY - minY) + padY * 2f;

            // Soft dark radial pill behind the word — keeps the same dark rain theme while maximizing contrast.
            var pill = new RoundedRectangle(new System.Drawing.RectangleF(bx, by, bw, bh), 18f, 18f);
            using var pillBg = ctx.Canvas.CreateSolidColorBrush(new Color4(0.02f, 0.02f, 0.04f, 0.48f * opacity));
            ctx.Canvas.FillRoundedRectangle(pill, pillBg);

            // Subtle crisp corner brackets + hairline outline in palette color (pure ASCII/terminal look).
            using var outlineBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(frame.Color0.Rf, frame.Color0.Gf, frame.Color0.Bf, 0.24f * opacity));
            ctx.Canvas.DrawRoundedRectangle(pill, outlineBrush, 1.2f);

            float br = Math.Min(20f, Math.Min(bw, bh) * 0.28f);
            using var cornerBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(frame.Color1.Rf, frame.Color1.Gf, frame.Color1.Bf, 0.78f * opacity));
            // Top-left bracket
            ctx.Canvas.DrawLine(new Vector2(bx, by + br), new Vector2(bx, by), cornerBrush, 2.2f);
            ctx.Canvas.DrawLine(new Vector2(bx, by), new Vector2(bx + br, by), cornerBrush, 2.2f);
            // Top-right bracket
            ctx.Canvas.DrawLine(new Vector2(bx + bw - br, by), new Vector2(bx + bw, by), cornerBrush, 2.2f);
            ctx.Canvas.DrawLine(new Vector2(bx + bw, by), new Vector2(bx + bw, by + br), cornerBrush, 2.2f);
            // Bottom-left bracket
            ctx.Canvas.DrawLine(new Vector2(bx, by + bh - br), new Vector2(bx, by + bh), cornerBrush, 2.2f);
            ctx.Canvas.DrawLine(new Vector2(bx, by + bh), new Vector2(bx + br, by + bh), cornerBrush, 2.2f);
            // Bottom-right bracket
            ctx.Canvas.DrawLine(new Vector2(bx + bw - br, by + bh), new Vector2(bx + bw, by + bh), cornerBrush, 2.2f);
            ctx.Canvas.DrawLine(new Vector2(bx + bw, by + bh - br), new Vector2(bx + bw, by + bh), cornerBrush, 2.2f);
        }

        // Advance and draw crumbling + active block letters in one atlas batch.
        float fishR = Math.Max(w * 0.42f, 320f);
        float fishK = frame.FisheyeIntensity;
        atlas.BeginBatch(ctx.Canvas, out var prevMode);
        try
        {
            for (int i = _crumbling.Count - 1; i >= 0; i--)
            {
                var p = _crumbling[i];
                p.Age += dt;
                p.TargetY += p.CrumbleSpeed * dt;
                p.TargetX += p.DriftX * dt;
                p.CrumbleSpeed += 320f * dt;

                float alpha = Math.Clamp(1f - p.Age / 0.85f, 0f, 0.72f) * opacity;
                if (alpha <= 0.02f || p.TargetY > h + 30f)
                {
                    _crumbling.RemoveAt(i);
                    continue;
                }

                var (fx, fy, fs, _) = TextMotionHelper.ApplyFisheye(p.TargetX, p.TargetY, cx, cy, fishR, fishK);
                var col = frame.Color1;
                atlas.DrawChar(ctx.Canvas, p.Glyph, fx, fy, p.CellW * fs, p.CellH * fs,
                    new Color4(col.Rf, col.Gf, col.Bf, alpha));
            }

            if (_pixels.Count > 0)
            {
                // Lock progress driven by song word timing so fast & slow songs match naturally.
                float prog = line.Words is { Count: > 0 } && frame.WordIndex >= 0
                    ? Math.Clamp(frame.WordProgress, 0f, 1f)
                    : 1f;

                int rainTick = (int)(frame.ElapsedSeconds * 20.0);
                foreach (var p in _pixels)
                {
                    float localT = Math.Clamp((prog - p.DelayFraction) / 0.34f, 0f, 1f);
                    float ease = 1f - MathF.Pow(1f - localT, 3f);
                    float rawX = p.TargetX + driftX;
                    float rawY = p.TargetY - (1f - ease) * p.SpawnOffsetY + driftY;
                    var (fx, fy, fs, _) = TextMotionHelper.ApplyFisheye(rawX, rawY, cx, cy, fishR, fishK);
                    float dw = p.CellW * fs;
                    float dh = p.CellH * fs;
                    bool locked = localT >= 0.96f;

                    int glyphIdx = Math.Abs(rainTick + (int)p.TargetX) % RainChars.Length;
                    char glyph = locked ? p.Glyph : RainChars[glyphIdx];

                    // Crisp dark outline pass behind every glyph so words read instantly against any background.
                    float outAlpha = (locked ? 0.85f : 0.45f) * opacity;
                    var outCol = new Color4(0f, 0f, 0f, outAlpha);
                    atlas.DrawChar(ctx.Canvas, glyph, fx - 1.5f, fy, dw, dh, outCol);
                    atlas.DrawChar(ctx.Canvas, glyph, fx + 1.5f, fy, dw, dh, outCol);
                    atlas.DrawChar(ctx.Canvas, glyph, fx, fy + 1.8f, dw, dh, outCol);

                    var col = locked
                        ? RgbColor.Lerp(frame.Color0, RgbColor.White, 0.62f)
                        : frame.Color0;
                    float alpha = (locked ? 0.99f : (0.40f + 0.58f * ease)) * opacity;
                    atlas.DrawChar(ctx.Canvas, glyph, fx, fy, dw, dh,
                        new Color4(col.Rf, col.Gf, col.Bf, alpha));
                }
            }
        }
        finally
        {
            atlas.EndBatch(ctx.Canvas, prevMode);
        }

        // Crisp full-line context caption underneath.
        EnsureFallbackFormats(ctx.DWrite, h);
        {
            string ctxFam = ctx.Fonts?.PickFamilyForText(line.Text, isDisplay: false) ?? BundledFonts.AsciiMono;
            float ctxSize = Math.Clamp(h * 0.032f, 18f, 28f) * Math.Clamp(sizeScale * 0.90f, 0.7f, 1.35f);
            IDWriteTextFormat? ownedCtx = ctx.Fonts?.CreateFormat(ctxFam, ctxSize, FontWeight.Medium, TextAlignment.Center, ParagraphAlignment.Near, WordWrapping.Wrap);
            try
            {
                var fmt = ownedCtx ?? _contextFormat!;
                float ctxY = Math.Min(h - 96f, cy + h * 0.16f + driftY * 0.4f);
                var rect = new Rect(cx - w * 0.40f + driftX * 0.4f, ctxY, w * 0.80f, 88f);
                using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.62f * opacity));
                using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.76f * opacity));
                ctx.Canvas.DrawText(line.Text, fmt, new Rect(rect.X, rect.Y + 2f, rect.Width, rect.Height), shadow);
                ctx.Canvas.DrawText(line.Text, fmt, rect, brush);
            }
            finally
            {
                ownedCtx?.Dispose();
            }
        }

        // Non-ASCII (Telugu/Hindi) active word display using bundled Ramabhadra / Kalam with subtle dark pill + brackets.
        if (activeWord.Length > 0 && !IsAsciiOnly(activeWord))
        {
            string fbFam = ctx.Fonts?.PickFamilyForText(activeWord, isDisplay: true) ?? BundledFonts.TeluguDisplay;
            float fbSize = Math.Clamp(h * 0.098f, 46f, 96f) * sizeScale;
            IDWriteTextFormat? ownedFb = ctx.Fonts?.CreateFormat(fbFam, fbSize, FontWeight.Normal, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.NoWrap);
            try
            {
                var fmt = ownedFb ?? _fallbackFormat!;
                using var measure = ctx.DWrite.CreateTextLayout(activeWord, fmt, w * 0.84f, fbSize * 1.6f);
                float padX = 28f, padY = 14f;
                float bw = Math.Max(140f, measure.Metrics.WidthIncludingTrailingWhitespace + padX * 2f);
                float bh = Math.Max(fbSize * 1.25f, measure.Metrics.Height + padY * 2f);
                float bx = cx - bw * 0.5f + driftX;
                float by = cy - bh * 0.5f + driftY;

                var pill = new RoundedRectangle(new System.Drawing.RectangleF(bx, by, bw, bh), 18f, 18f);
                using var pillBg = ctx.Canvas.CreateSolidColorBrush(new Color4(0.02f, 0.02f, 0.04f, 0.50f * opacity));
                using var outlineBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(frame.Color0.Rf, frame.Color0.Gf, frame.Color0.Bf, 0.30f * opacity));
                ctx.Canvas.FillRoundedRectangle(pill, pillBg);
                ctx.Canvas.DrawRoundedRectangle(pill, outlineBrush, 1.2f);

                float br = Math.Min(18f, bh * 0.28f);
                using var cornerBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(frame.Color1.Rf, frame.Color1.Gf, frame.Color1.Bf, 0.82f * opacity));
                ctx.Canvas.DrawLine(new Vector2(bx, by + br), new Vector2(bx, by), cornerBrush, 2.2f);
                ctx.Canvas.DrawLine(new Vector2(bx, by), new Vector2(bx + br, by), cornerBrush, 2.2f);
                ctx.Canvas.DrawLine(new Vector2(bx + bw - br, by), new Vector2(bx + bw, by), cornerBrush, 2.2f);
                ctx.Canvas.DrawLine(new Vector2(bx + bw, by), new Vector2(bx + bw, by + br), cornerBrush, 2.2f);
                ctx.Canvas.DrawLine(new Vector2(bx, by + bh - br), new Vector2(bx, by + bh), cornerBrush, 2.2f);
                ctx.Canvas.DrawLine(new Vector2(bx, by + bh), new Vector2(bx + br, by + bh), cornerBrush, 2.2f);
                ctx.Canvas.DrawLine(new Vector2(bx + bw - br, by + bh), new Vector2(bx + bw, by + bh), cornerBrush, 2.2f);
                ctx.Canvas.DrawLine(new Vector2(bx + bw, by + bh - br), new Vector2(bx + bw, by + bh), cornerBrush, 2.2f);

                var (_, _, fs, ft) = TextMotionHelper.ApplyFisheye(cx + driftX, cy + driftY, cx, cy, fishR, fishK);
                var savedT = ctx.Canvas.Transform;
                if (Math.Abs(fs - 1f) > 0.001f || Math.Abs(ft) > 0.001f)
                    ctx.Canvas.Transform = Matrix3x2.CreateRotation(ft, new Vector2(cx + driftX, cy + driftY)) *
                                           Matrix3x2.CreateScale(fs, fs, new Vector2(cx + driftX, cy + driftY)) * savedT;
                try
                {
                    var rect = new Rect(bx, by, bw, bh);
                    var c = RgbColor.Lerp(frame.Color0, RgbColor.White, 0.52f);
                    using var shadow = ctx.Canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 0.72f * opacity));
                    using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(c.Rf, c.Gf, c.Bf, 0.99f * opacity));
                    ctx.Canvas.DrawText(activeWord, fmt, new Rect(rect.X, rect.Y + 3f, rect.Width, rect.Height), shadow);
                    ctx.Canvas.DrawText(activeWord, fmt, rect, brush);
                }
                finally
                {
                    ctx.Canvas.Transform = savedT;
                }
            }
            finally
            {
                ownedFb?.Dispose();
            }
        }
    }

    private void BuildBlockPixels(string word, float viewportW, float cx, float cy, float sizeScale, GlyphAtlas atlas)
    {
        string upper = word.ToUpperInvariant();
        if (upper.Length > 14)
            upper = upper[..14];

        float baseCellW = atlas.CellWidth * 0.82f;
        float baseCellH = atlas.CellHeight * 0.82f;
        float rawStepX = baseCellW * 0.96f;
        float rawStepY = baseCellH * 0.92f;
        float rawTotalW = upper.Length * (6f * rawStepX) - rawStepX;

        float maxW = viewportW * 0.82f;
        float fit = rawTotalW > maxW
            ? maxW / rawTotalW
            : Math.Min(1.75f, (maxW * 0.72f) / Math.Max(1f, rawTotalW));
        float scale = fit * sizeScale;

        // Re-clamp after user sizeScale so large settings never spill off screen.
        if (rawTotalW * scale > maxW)
            scale = maxW / rawTotalW;

        float stepX = rawStepX * scale;
        float stepY = rawStepY * scale;
        float drawW = baseCellW * scale;
        float drawH = baseCellH * scale;
        float glyphW = 6f * stepX;
        float totalW = upper.Length * glyphW - stepX;

        float startX = cx - totalW * 0.5f;
        float startY = cy - (7f * stepY) * 0.5f;
        var rng = Random.Shared;

        for (int ci = 0; ci < upper.Length; ci++)
        {
            byte[] rows = GetGlyphRows(upper[ci]);
            float gx = startX + ci * glyphW;
            float charBias = upper.Length > 1 ? (ci / (float)(upper.Length - 1)) * 0.34f : 0f;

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
                        SpawnOffsetY = (70f + rng.NextSingle() * 140f) * Math.Clamp(scale, 0.6f, 1.4f),
                        DelayFraction = charBias + rng.NextSingle() * 0.16f,
                        CrumbleSpeed = 90f + rng.NextSingle() * 150f,
                        DriftX = (rng.NextSingle() - 0.5f) * 38f,
                        CellW = drawW,
                        CellH = drawH,
                        Glyph = RainChars[rng.Next(RainChars.Length)]
                    });
                }
            }
        }
    }

    private void EnsureFallbackFormats(IDWriteFactory dwrite, float h)
    {
        if (_fallbackFormat is null)
        {
            _fallbackFormat = dwrite.CreateTextFormat("Segoe UI", null, FontWeight.Bold, FontStyle.Normal, FontStretch.Normal, Math.Clamp(h * 0.088f, 44f, 88f), "");
            _fallbackFormat.TextAlignment = TextAlignment.Center;
            _fallbackFormat.ParagraphAlignment = ParagraphAlignment.Center;
        }
        if (_contextFormat is null)
        {
            _contextFormat = dwrite.CreateTextFormat("Cascadia Mono", null, FontWeight.Medium, FontStyle.Normal, FontStretch.Normal, Math.Clamp(h * 0.032f, 18f, 28f), "");
            _contextFormat.TextAlignment = TextAlignment.Center;
            _contextFormat.ParagraphAlignment = ParagraphAlignment.Near;
        }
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
        '.' => [0x00, 0x00, 0x00, 0x00, 0x00, 0x0C, 0x0C],
        ',' => [0x00, 0x00, 0x00, 0x00, 0x04, 0x04, 0x08],
        ':' => [0x00, 0x0C, 0x0C, 0x00, 0x0C, 0x0C, 0x00],
        ';' => [0x00, 0x04, 0x00, 0x00, 0x04, 0x04, 0x08],
        '-' => [0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00],
        '+' => [0x00, 0x04, 0x04, 0x1F, 0x04, 0x04, 0x00],
        '&' => [0x0C, 0x12, 0x14, 0x08, 0x15, 0x12, 0x0D],
        '/' => [0x01, 0x02, 0x02, 0x04, 0x08, 0x08, 0x10],
        '(' => [0x02, 0x04, 0x08, 0x08, 0x08, 0x04, 0x02],
        ')' => [0x08, 0x04, 0x02, 0x02, 0x02, 0x04, 0x08],
        '\'' => [0x04, 0x04, 0x08, 0x00, 0x00, 0x00, 0x00],
        '"' => [0x0A, 0x0A, 0x14, 0x00, 0x00, 0x00, 0x00],
        '*' => [0x00, 0x15, 0x0E, 0x1F, 0x0E, 0x15, 0x00],
        '#' => [0x0A, 0x0A, 0x1F, 0x0A, 0x1F, 0x0A, 0x0A],
        _ => [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]
    };

    public void Dispose()
    {
        _fallbackFormat?.Dispose();
        _contextFormat?.Dispose();
        _fallbackFormat = null;
        _contextFormat = null;
    }
}
