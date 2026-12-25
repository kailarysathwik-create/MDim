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
/// ASCII Rain lyric style with selectable VisualTheme:
/// - Cel: dim unshaded ASCII characters rush in, then snap with squash-and-stretch into a solid
///   shaped DirectWrite word (English, Telugu, Hindi, any language) featuring 3 flat album-palette
///   tones (highlight / base / shade), thick dark ink outline, thin light outer rim, and solid
///   down-right 3D shadow — then breaks back into falling ASCII characters on exit. Zero blur or gradients!
/// - Neon: glowing falling monospace rain locking into block letters.
/// </summary>
public sealed class AsciiRainLyricStyle : ID2DLyricStyle, IDisposable
{
    private const string RainChars = "01#@$%*+=:-<>[]/\\";

    public string Id => "ascii-rain";
    public string DisplayName => "ASCII Rain";
    public string Description => "Dim ASCII rain rushes in and snaps into a solid cel-shaded or neon word, then crumbles away.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.Ascii;

    private sealed class RainDrop
    {
        public float TargetX;
        public float TargetY;
        public float SpawnX;
        public float SpawnY;
        public float Delay;
        public float FallSpeed;
        public float DriftX;
        public float Age;
        public char Glyph;
    }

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
        public int Row;
        public char Glyph;
    }

    private enum RainSpeedMode
    {
        Slow,   // < 2.0 wps: 1 word, full rain assembly and dissolve
        Medium, // 2.0 - 3.5 wps: 2-3 words, quick 120 ms assembly
        Fast    // > 3.5 wps: up to 4 words, already solid, lighting up in turn, rain background only
    }

    private int _cachedLineIdx = int.MinValue;
    private int _cachedWordIdx = int.MinValue;
    private int _cachedChunkStart = int.MinValue;
    private RainSpeedMode _lineSpeedMode = RainSpeedMode.Slow;
    private int _speedModeLineIdx = int.MinValue;
    private double _chunkEnteredAt;
    private string _cachedWord = string.Empty;
    private float _cachedSizeScale;
    private float _cachedVertPos;
    private float _cachedW;
    private float _cachedH;
    private VisualTheme _cachedTheme;

    private readonly List<RainDrop> _celDrops = [];
    private readonly List<RainDrop> _celFalling = [];
    private readonly List<BlockPixel> _neonPixels = [];
    private readonly List<BlockPixel> _neonCrumbling = [];

    private IDWriteTextFormat? _fallbackFormat;
    private IDWriteTextFormat? _contextFormat;
    private IDWriteTextFormat? _celWordFmt;
    private IDWriteTextLayout? _celWordLayout;
    private float _celWordW = 240f;
    private float _celWordH = 80f;
    private float _celFitSize = 64f;
    private ID2D1Bitmap1? _celSprite;
    private int _celSpriteW;
    private int _celSpriteH;
    private int _celSpriteHighlightIdx = int.MinValue;
    private RgbColor _celSpriteC0;
    private RgbColor _celSpriteC1;
    private ID2D1SolidColorBrush? _ctxShadowBrush;
    private ID2D1SolidColorBrush? _ctxTextBrush;
    private string _cachedCtxText = string.Empty;
    private float _cachedCtxSize;
    private IDWriteTextFormat? _cachedCtxFmt;
    private IDWriteTextLayout? _cachedCtxLayout;
    private float _cachedCtxW;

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

        if (frame.VisualTheme == VisualTheme.Cel)
        {
            RenderCelMode(ctx, atlas, line, activeWord, w, h, cx, cy, driftX, driftY, sizeScale, dt, opacity);
        }
        else
        {
            RenderNeonMode(ctx, atlas, line, activeWord, w, h, cx, cy, driftX, driftY, sizeScale, dt, opacity);
        }
    }

    private void RenderCelMode(
        in D2DRenderContext ctx,
        GlyphAtlas atlas,
        LyricLine line,
        string activeWord,
        float w,
        float h,
        float cx,
        float cy,
        float driftX,
        float driftY,
        float sizeScale,
        float dt,
        float opacity)
    {
        // Lock speed mode ONCE per phrase/line break so it never flickers mid-line!
        if (ctx.Frame.CurrentLineIndex != _speedModeLineIdx)
        {
            _speedModeLineIdx = ctx.Frame.CurrentLineIndex;
            _lineSpeedMode = ComputePhraseSpeedMode(line);
        }

        // Long held words (>= 1.15s) always get the full assembly & dissolve effect.
        double curWordDur = 0.0;
        if (line.Words is { Count: > 0 } wList && ctx.Frame.WordIndex >= 0)
        {
            int wi = Math.Clamp(ctx.Frame.WordIndex, 0, wList.Count - 1);
            double wEnd = wi + 1 < wList.Count ? wList[wi + 1].Time : (line.EndTime ?? (wList[wi].Time + 0.8));
            curWordDur = wList[wi].GetEffectiveEnd(wEnd) - wList[wi].Time;
        }
        var effectiveMode = curWordDur >= 1.15 ? RainSpeedMode.Slow : _lineSpeedMode;

        // Build displayed chunk string based on speed mode (1 word / 2-3 words / up to 4 words).
        int chunkSize = effectiveMode switch
        {
            RainSpeedMode.Medium => 3,
            RainSpeedMode.Fast => 4,
            _ => 1
        };

        string displayPhrase = activeWord;
        int chunkStart = Math.Max(0, ctx.Frame.WordIndex);
        int localHighlightIdx = 0;
        IReadOnlyList<LyricWord>? lineWords = line.Words;
        if (lineWords is { Count: > 0 } && ctx.Frame.WordIndex >= 0 && chunkSize > 1)
        {
            int wi = Math.Clamp(ctx.Frame.WordIndex, 0, lineWords.Count - 1);
            chunkStart = (wi / chunkSize) * chunkSize;
            int chunkEnd = Math.Min(lineWords.Count, chunkStart + chunkSize);
            localHighlightIdx = wi - chunkStart;
            displayPhrase = string.Join(" ", lineWords.Skip(chunkStart).Take(chunkEnd - chunkStart).Select(x => x.Text.Trim()).Where(x => x.Length > 0));
        }

        bool layoutChanged = Math.Abs(w - _cachedW) > 1f ||
                             Math.Abs(h - _cachedH) > 1f ||
                             Math.Abs(sizeScale - _cachedSizeScale) > 0.01f ||
                             Math.Abs(frameVert(ctx) - _cachedVertPos) > 0.01f ||
                             _cachedTheme != VisualTheme.Cel;

        bool chunkChanged = ctx.Frame.CurrentLineIndex != _cachedLineIdx ||
                            chunkStart != _cachedChunkStart ||
                            !string.Equals(displayPhrase, _cachedWord, StringComparison.Ordinal) ||
                            layoutChanged;

        if (chunkChanged || _celWordLayout is null)
        {
            _celWordLayout?.Dispose();
            _celWordLayout = null;
            _celWordFmt?.Dispose();
            _celWordFmt = null;
            _celSprite?.Dispose();
            _celSprite = null;
            _celSpriteHighlightIdx = int.MinValue;

            string wordFamily = ctx.Fonts?.PickFamilyForText(displayPhrase, isDisplay: true) ?? BundledFonts.DisplayLatin;
            float baseSize = Math.Clamp(h * (chunkSize > 1 ? 0.098f : 0.125f), 46f, 128f) * sizeScale;
            _celFitSize = string.IsNullOrEmpty(displayPhrase)
                ? baseSize
                : TextMotionHelper.FitFontSize(ctx, displayPhrase, wordFamily, baseSize, w * 0.80f, maxLines: 1);

            _celWordFmt = ctx.Fonts is not null
                ? ctx.Fonts.CreateFormat(wordFamily, _celFitSize, FontWeight.Bold, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.NoWrap)
                : null;
            var activeFmt = _celWordFmt ?? EnsureFallbackAndGet(ctx.DWrite, h);
            if (!string.IsNullOrEmpty(displayPhrase))
            {
                _celWordLayout = ctx.DWrite.CreateTextLayout(displayPhrase, activeFmt, w * 0.84f, _celFitSize * 1.8f);
                _celWordW = Math.Max(100f, _celWordLayout.Metrics.WidthIncludingTrailingWhitespace);
                _celWordH = Math.Max(_celFitSize * 0.95f, _celWordLayout.Metrics.Height);
            }
            else
            {
                _celWordW = 240f;
                _celWordH = _celFitSize * 1.2f;
            }
        }

        float fitSize = _celFitSize;
        float wordW = _celWordW;
        float wordH = _celWordH;
        var wordLayout = _celWordLayout;

        if (chunkChanged)
        {
            if (!layoutChanged && _celDrops.Count > 0)
            {
                foreach (var d in _celDrops)
                {
                    d.Age = 0f;
                    d.SpawnX = d.TargetX;
                    d.SpawnY = d.TargetY;
                    d.FallSpeed = 140f + Random.Shared.NextSingle() * 210f;
                    d.DriftX = (Random.Shared.NextSingle() - 0.5f) * 85f;
                    if (_celFalling.Count < 160)
                        _celFalling.Add(d);
                }
            }
            _celDrops.Clear();

            _cachedLineIdx = ctx.Frame.CurrentLineIndex;
            _cachedWordIdx = ctx.Frame.WordIndex;
            _cachedChunkStart = chunkStart;
            _chunkEnteredAt = ctx.Frame.ElapsedSeconds;
            _cachedWord = displayPhrase;
            _cachedW = w;
            _cachedH = h;
            _cachedSizeScale = sizeScale;
            _cachedVertPos = ctx.Frame.LyricVerticalPosition;
            _cachedTheme = VisualTheme.Cel;

            if (!string.IsNullOrEmpty(displayPhrase))
            {
                int dropCount = Math.Clamp((int)(wordW / 18f), 18, 44);
                var rng = Random.Shared;
                for (int i = 0; i < dropCount; i++)
                {
                    float tx = cx - wordW * 0.48f + (i / (float)Math.Max(1, dropCount - 1)) * wordW * 0.96f;
                    float ty = cy + (rng.NextSingle() - 0.5f) * wordH * 0.72f;
                    float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                    float dist = 90f + rng.NextSingle() * 140f;
                    _celDrops.Add(new RainDrop
                    {
                        TargetX = tx,
                        TargetY = ty,
                        SpawnX = tx + MathF.Cos(ang) * dist * 0.45f,
                        SpawnY = ty - Math.Abs(MathF.Sin(ang) * dist) - 45f,
                        Delay = rng.NextSingle() * 0.14f,
                        FallSpeed = 120f + rng.NextSingle() * 180f,
                        DriftX = (rng.NextSingle() - 0.5f) * 40f,
                        Glyph = RainChars[rng.Next(RainChars.Length)]
                    });
                }
            }
        }

        try
        {

            float prog = line.Words is { Count: > 0 } && ctx.Frame.WordIndex >= 0
                ? Math.Clamp(ctx.Frame.WordProgress, 0f, 1f)
                : 0.55f;
            float chunkAge = (float)Math.Max(0.0, ctx.Frame.ElapsedSeconds - _chunkEnteredAt);

            float cw = atlas.CellWidth * 0.78f;
            float ch = atlas.CellHeight * 0.78f;
            var dimRainCol = new Color4(ctx.Frame.Color0.Rf * 0.72f, ctx.Frame.Color0.Gf * 0.72f, ctx.Frame.Color0.Bf * 0.72f, 0.34f * opacity);
            int tick = (int)(ctx.Frame.ElapsedSeconds * 22.0);

            // 1) Draw dim, unshaded rain characters (no outline, no shadow).
            atlas.BeginBatch(ctx.Canvas, out var prevMode);
            try
            {
                for (int i = _celFalling.Count - 1; i >= 0; i--)
                {
                    var d = _celFalling[i];
                    d.Age += dt;
                    d.SpawnY += d.FallSpeed * dt;
                    d.SpawnX += d.DriftX * dt;
                    d.FallSpeed += 380f * dt;

                    float alpha = Math.Clamp(1f - d.Age / 0.75f, 0f, 0.38f) * opacity;
                    if (alpha <= 0.015f || d.SpawnY > h + 24f)
                    {
                        _celFalling.RemoveAt(i);
                        continue;
                    }

                    atlas.DrawChar(ctx.Canvas, d.Glyph, d.SpawnX, d.SpawnY, cw, ch,
                        new Color4(dimRainCol.R, dimRainCol.G, dimRainCol.B, alpha));
                }

                if (effectiveMode == RainSpeedMode.Fast)
                {
                    // Fast mode: dim rain stays gently in background only, no word assembly.
                    for (int i = 0; i < _celDrops.Count; i++)
                    {
                        var d = _celDrops[i];
                        float ry = (d.TargetY - 90f + ((float)ctx.Frame.ElapsedSeconds * d.FallSpeed + i * 37f) % 240f);
                        char g = RainChars[Math.Abs(tick + i * 5) % RainChars.Length];
                        atlas.DrawChar(ctx.Canvas, g, d.TargetX + driftX, ry, cw, ch,
                            new Color4(dimRainCol.R, dimRainCol.G, dimRainCol.B, 0.24f * opacity));
                    }
                }
                else if (effectiveMode == RainSpeedMode.Medium)
                {
                    // Quick 120 ms assembly.
                    if (chunkAge < 0.14f)
                    {
                        float lt = Math.Clamp(chunkAge / 0.12f, 0f, 1f);
                        float ease = 1f - MathF.Pow(1f - lt, 3f);
                        foreach (var d in _celDrops)
                        {
                            float x = d.SpawnX + (d.TargetX - d.SpawnX) * ease + driftX;
                            float y = d.SpawnY + (d.TargetY - d.SpawnY) * ease + driftY;
                            char g = RainChars[Math.Abs(tick + (int)d.TargetX) % RainChars.Length];
                            atlas.DrawChar(ctx.Canvas, g, x, y, cw, ch, dimRainCol);
                        }
                    }
                }
                else
                {
                    // Slow mode: full assembly and break-apart dissolve.
                    if (prog < 0.40f)
                    {
                        foreach (var d in _celDrops)
                        {
                            float lt = Math.Clamp((prog - d.Delay) / 0.24f, 0f, 1f);
                            float ease = 1f - MathF.Pow(1f - lt, 3f);
                            float x = d.SpawnX + (d.TargetX - d.SpawnX) * ease + driftX;
                            float y = d.SpawnY + (d.TargetY - d.SpawnY) * ease + driftY;
                            char g = RainChars[Math.Abs(tick + (int)d.TargetX) % RainChars.Length];
                            atlas.DrawChar(ctx.Canvas, g, x, y, cw, ch, dimRainCol);
                        }
                    }
                    else if (prog > 0.84f)
                    {
                        float ex = (prog - 0.84f) / 0.16f;
                        foreach (var d in _celDrops)
                        {
                            float y = d.TargetY + driftY + ex * ex * (120f + d.FallSpeed * 0.35f);
                            float x = d.TargetX + driftX + d.DriftX * ex * 0.9f;
                            float alpha = (1f - ex) * 0.40f * opacity;
                            if (alpha > 0.01f)
                                atlas.DrawChar(ctx.Canvas, d.Glyph, x, y, cw, ch,
                                    new Color4(dimRainCol.R, dimRainCol.G, dimRainCol.B, alpha));
                        }
                    }
                }
            }
            finally
            {
                atlas.EndBatch(ctx.Canvas, prevMode);
            }

            // 2) Draw the SOLID 3-tone Cel-Shaded word/phrase.
            bool showSolid = effectiveMode switch
            {
                RainSpeedMode.Fast => true,
                RainSpeedMode.Medium => chunkAge >= 0.05f,
                _ => prog >= 0.22f && prog <= 0.93f
            };
            if (wordLayout is not null && showSolid)
            {
                float snapT = effectiveMode switch
                {
                    RainSpeedMode.Fast => 1f,
                    RainSpeedMode.Medium => Math.Clamp((chunkAge - 0.05f) / 0.12f, 0f, 1f),
                    _ => Math.Clamp((prog - 0.22f) / 0.24f, 0f, 1f)
                };
                float exitFade = effectiveMode == RainSpeedMode.Slow && prog > 0.82f
                    ? Math.Clamp((0.93f - prog) / 0.11f, 0f, 1f)
                    : 1f;
                float wordAlpha = opacity * exitFade;

                if (wordAlpha > 0.01f)
                {
                    int activeHighlight = chunkSize > 1 ? localHighlightIdx : -1;
                    EnsureCelSprite(ctx, wordLayout, displayPhrase, w * 0.84f, fitSize * 1.8f, wordH, activeHighlight);

                    var (sx, sy) = TextMotionHelper.CelSquashStretch(snapT);
                    float drawCx = cx + driftX;
                    float drawCy = cy + driftY;

                    if (_celSprite is not null)
                    {
                        float sw = _celSpriteW / Math.Max(0.5f, ctx.Frame.DpiScale);
                        float sh = _celSpriteH / Math.Max(0.5f, ctx.Frame.DpiScale);
                        var saved = ctx.Canvas.Transform;
                        ctx.Canvas.Transform = Matrix3x2.CreateScale(sx, sy, new Vector2(drawCx, drawCy)) * saved;
                        try
                        {
                            ctx.Canvas.DrawBitmap(
                                _celSprite,
                                new Rect(drawCx - sw * 0.5f, drawCy - sh * 0.5f, sw, sh),
                                wordAlpha,
                                BitmapInterpolationMode.Linear,
                                new Rect(0f, 0f, sw, sh));
                        }
                        finally
                        {
                            ctx.Canvas.Transform = saved;
                        }
                    }
                }
            }

            DrawContextLine(ctx, line.Text, w, h, cx, cy, driftX, driftY, sizeScale, opacity, isCel: true);
        }
        finally
        {
            // Layout & format are cached until chunk/viewport change.
        }
    }

    private static RainSpeedMode ComputePhraseSpeedMode(LyricLine line)
    {
        if (line.Words is not { Count: >= 2 } words)
            return RainSpeedMode.Slow;

        double end = line.EndTime ?? (words[^1].Time + 0.6);
        double dur = Math.Max(0.4, end - words[0].Time);
        double wps = words.Count / dur;
        if (wps > 3.5) return RainSpeedMode.Fast;
        if (wps >= 2.0) return RainSpeedMode.Medium;
        return RainSpeedMode.Slow;
    }

    private void RenderNeonMode(
        in D2DRenderContext ctx,
        GlyphAtlas atlas,
        LyricLine line,
        string activeWord,
        float w,
        float h,
        float cx,
        float cy,
        float driftX,
        float driftY,
        float sizeScale,
        float dt,
        float opacity)
    {
        bool layoutChanged = Math.Abs(w - _cachedW) > 1f ||
                             Math.Abs(h - _cachedH) > 1f ||
                             Math.Abs(sizeScale - _cachedSizeScale) > 0.01f ||
                             Math.Abs(ctx.Frame.LyricVerticalPosition - _cachedVertPos) > 0.01f ||
                             _cachedTheme != VisualTheme.Neon;

        bool isNewWord = ctx.Frame.CurrentLineIndex != _cachedLineIdx ||
                         ctx.Frame.WordIndex != _cachedWordIdx ||
                         !string.Equals(activeWord, _cachedWord, StringComparison.Ordinal) ||
                         layoutChanged;

        if (isNewWord)
        {
            if (!layoutChanged)
            {
                foreach (var p in _neonPixels)
                {
                    p.Age = 0f;
                    if (_neonCrumbling.Count < 420)
                        _neonCrumbling.Add(p);
                }
            }
            _neonPixels.Clear();

            _cachedLineIdx = ctx.Frame.CurrentLineIndex;
            _cachedWordIdx = ctx.Frame.WordIndex;
            _cachedWord = activeWord;
            _cachedW = w;
            _cachedH = h;
            _cachedSizeScale = sizeScale;
            _cachedVertPos = ctx.Frame.LyricVerticalPosition;
            _cachedTheme = VisualTheme.Neon;

            if (activeWord.Length > 0 && IsAsciiOnly(activeWord))
                BuildNeonBlockPixels(activeWord, w, cx, cy, sizeScale, atlas);
        }

        atlas.BeginBatch(ctx.Canvas, out var prevMode);
        try
        {
            for (int i = _neonCrumbling.Count - 1; i >= 0; i--)
            {
                var p = _neonCrumbling[i];
                p.Age += dt;
                p.TargetY += p.CrumbleSpeed * dt;
                p.TargetX += p.DriftX * dt;
                p.CrumbleSpeed += 320f * dt;

                float alpha = Math.Clamp(1f - p.Age / 0.85f, 0f, 0.72f) * opacity;
                if (alpha <= 0.02f || p.TargetY > h + 30f)
                {
                    _neonCrumbling.RemoveAt(i);
                    continue;
                }

                atlas.DrawChar(ctx.Canvas, p.Glyph, p.TargetX, p.TargetY, p.CellW, p.CellH,
                    new Color4(ctx.Frame.Color1.Rf, ctx.Frame.Color1.Gf, ctx.Frame.Color1.Bf, alpha));
            }

            if (_neonPixels.Count > 0)
            {
                float prog = line.Words is { Count: > 0 } && ctx.Frame.WordIndex >= 0
                    ? Math.Clamp(ctx.Frame.WordProgress, 0f, 1f)
                    : 1f;
                int rainTick = (int)(ctx.Frame.ElapsedSeconds * 20.0);

                foreach (var p in _neonPixels)
                {
                    float localT = Math.Clamp((prog - p.DelayFraction) / 0.34f, 0f, 1f);
                    float ease = 1f - MathF.Pow(1f - localT, 3f);
                    float fx = p.TargetX + driftX;
                    float fy = p.TargetY - (1f - ease) * p.SpawnOffsetY + driftY;
                    bool locked = localT >= 0.96f;

                    char glyph = locked ? p.Glyph : RainChars[Math.Abs(rainTick + (int)p.TargetX) % RainChars.Length];
                    var col = locked ? RgbColor.Lerp(ctx.Frame.Color0, RgbColor.White, 0.56f) : ctx.Frame.Color0;
                    float alpha = (locked ? 0.98f : (0.38f + 0.58f * ease)) * opacity;
                    atlas.DrawChar(ctx.Canvas, glyph, fx, fy, p.CellW, p.CellH, new Color4(col.Rf, col.Gf, col.Bf, alpha));
                }
            }
        }
        finally
        {
            atlas.EndBatch(ctx.Canvas, prevMode);
        }

        DrawContextLine(ctx, line.Text, w, h, cx, cy, driftX, driftY, sizeScale, opacity, isCel: false);

        if (activeWord.Length > 0 && !IsAsciiOnly(activeWord))
        {
            string fbFam = ctx.Fonts?.PickFamilyForText(activeWord, isDisplay: true) ?? BundledFonts.TeluguDisplay;
            float fbSize = Math.Clamp(h * 0.098f, 46f, 96f) * sizeScale;
            IDWriteTextFormat? ownedFb = ctx.Fonts?.CreateFormat(fbFam, fbSize, FontWeight.Normal, TextAlignment.Center, ParagraphAlignment.Center, WordWrapping.NoWrap);
            try
            {
                var fmt = ownedFb ?? EnsureFallbackAndGet(ctx.DWrite, h);
                var rect = new Rect(cx - w * 0.42f + driftX, cy - fbSize * 0.90f + driftY, w * 0.84f, fbSize * 1.80f);
                var c = RgbColor.Lerp(ctx.Frame.Color0, RgbColor.White, 0.48f);
                using var glow = ctx.Canvas.CreateSolidColorBrush(new Color4(ctx.Frame.Color0.Rf, ctx.Frame.Color0.Gf, ctx.Frame.Color0.Bf, 0.40f * opacity));
                using var brush = ctx.Canvas.CreateSolidColorBrush(new Color4(c.Rf, c.Gf, c.Bf, 0.98f * opacity));
                ctx.Canvas.DrawText(activeWord, fmt, new Rect(rect.X - 2f, rect.Y, rect.Width, rect.Height), glow);
                ctx.Canvas.DrawText(activeWord, fmt, new Rect(rect.X + 2f, rect.Y, rect.Width, rect.Height), glow);
                ctx.Canvas.DrawText(activeWord, fmt, rect, brush);
            }
            finally
            {
                ownedFb?.Dispose();
            }
        }
    }

    private void EnsureCelSprite(
        in D2DRenderContext ctx,
        IDWriteTextLayout wordLayout,
        string displayPhrase,
        float boxW,
        float boxH,
        float wordH,
        int highlightIdx)
    {
        var c0 = ctx.Frame.Color0;
        var c1 = ctx.Frame.Color1;
        if (_celSprite is not null &&
            highlightIdx == _celSpriteHighlightIdx &&
            c0 == _celSpriteC0 &&
            c1 == _celSpriteC1)
        {
            return;
        }

        _celSprite?.Dispose();
        _celSprite = null;
        _celSpriteHighlightIdx = highlightIdx;
        _celSpriteC0 = c0;
        _celSpriteC1 = c1;

        float dpi = Math.Max(0.5f, ctx.Frame.DpiScale);
        float pad = 16f;
        float dipW = boxW + pad * 2f;
        float dipH = boxH + pad * 2f;
        int pxW = Math.Max(1, (int)MathF.Ceiling(dipW * dpi));
        int pxH = Math.Max(1, (int)MathF.Ceiling(dipH * dpi));

        var props = new Vortice.Direct2D1.BitmapProperties1(
            new Vortice.DCommon.PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
            96f * dpi,
            96f * dpi,
            Vortice.Direct2D1.BitmapOptions.Target);

        var sprite = ctx.Canvas.CreateBitmap(new SizeI(pxW, pxH), IntPtr.Zero, 0, props);
        var prevTarget = ctx.Canvas.Target;
        var prevTransform = ctx.Canvas.Transform;

        ctx.Canvas.EndDraw();
        ctx.Canvas.Target = sprite;
        ctx.Canvas.Transform = Matrix3x2.Identity;
        ctx.Canvas.BeginDraw();
        ctx.Canvas.Clear(new Color4(0f, 0f, 0f, 0f));

        try
        {
            var (hi, mid, shade, ink, rim) = TextMotionHelper.ComputeCelTones(c0, c1);
            var origin = new Vector2(pad, pad);
            float centerY = dipH * 0.5f;

            using var shadowBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(ink.Rf, ink.Gf, ink.Bf, 0.92f));
            using var rimBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(rim.Rf, rim.Gf, rim.Bf, 0.92f));
            using var inkBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(ink.Rf, ink.Gf, ink.Bf, 1f));
            using var hiBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(hi.Rf, hi.Gf, hi.Bf, 1f));
            using var midBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(mid.Rf, mid.Gf, mid.Bf, 1f));
            using var shadeBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(shade.Rf, shade.Gf, shade.Bf, 1f));

            ctx.Canvas.DrawTextLayout(origin + new Vector2(7f, 7f), wordLayout, shadowBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(5f, 5f), wordLayout, shadowBrush, DrawTextOptions.None);

            const float rimR = 6.2f;
            ctx.Canvas.DrawTextLayout(origin + new Vector2(-rimR, 0), wordLayout, rimBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(rimR, 0), wordLayout, rimBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(0, -rimR), wordLayout, rimBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(0, rimR), wordLayout, rimBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(-rimR * 0.72f, -rimR * 0.72f), wordLayout, rimBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(rimR * 0.72f, -rimR * 0.72f), wordLayout, rimBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(-rimR * 0.72f, rimR * 0.72f), wordLayout, rimBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(rimR * 0.72f, rimR * 0.72f), wordLayout, rimBrush, DrawTextOptions.None);

            const float inkR = 4.2f;
            ctx.Canvas.DrawTextLayout(origin + new Vector2(-inkR, 0), wordLayout, inkBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(inkR, 0), wordLayout, inkBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(0, -inkR), wordLayout, inkBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(0, inkR), wordLayout, inkBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(-inkR * 0.72f, -inkR * 0.72f), wordLayout, inkBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(inkR * 0.72f, -inkR * 0.72f), wordLayout, inkBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(-inkR * 0.72f, inkR * 0.72f), wordLayout, inkBrush, DrawTextOptions.None);
            ctx.Canvas.DrawTextLayout(origin + new Vector2(inkR * 0.72f, inkR * 0.72f), wordLayout, inkBrush, DrawTextOptions.None);

            float topBand = centerY - wordH * 0.14f;
            float botBand = centerY + wordH * 0.16f;

            ctx.Canvas.PushAxisAlignedClip(new Rect(0f, origin.Y, dipW, Math.Max(1f, topBand - origin.Y)), AntialiasMode.Aliased);
            ctx.Canvas.DrawTextLayout(origin, wordLayout, hiBrush, DrawTextOptions.None);
            ctx.Canvas.PopAxisAlignedClip();

            ctx.Canvas.PushAxisAlignedClip(new Rect(0f, topBand, dipW, Math.Max(1f, botBand - topBand)), AntialiasMode.Aliased);
            ctx.Canvas.DrawTextLayout(origin, wordLayout, midBrush, DrawTextOptions.None);
            ctx.Canvas.PopAxisAlignedClip();

            ctx.Canvas.PushAxisAlignedClip(new Rect(0f, botBand, dipW, Math.Max(1f, dipH - botBand)), AntialiasMode.Aliased);
            ctx.Canvas.DrawTextLayout(origin, wordLayout, shadeBrush, DrawTextOptions.None);
            ctx.Canvas.PopAxisAlignedClip();

            if (highlightIdx >= 0)
            {
                var parts = displayPhrase.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (highlightIdx < parts.Length)
                {
                    int searchPos = 0;
                    for (int pi = 0; pi < highlightIdx; pi++)
                        searchPos = displayPhrase.IndexOf(parts[pi], searchPos, StringComparison.Ordinal) + parts[pi].Length;
                    int hitStart = displayPhrase.IndexOf(parts[highlightIdx], searchPos, StringComparison.Ordinal);
                    if (hitStart >= 0)
                    {
                        var regs = wordLayout.HitTestTextRange((uint)hitStart, (uint)parts[highlightIdx].Length, origin.X, origin.Y);
                        using var litBrush = ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f));
                        foreach (var r in regs)
                        {
                            ctx.Canvas.PushAxisAlignedClip(new Rect(r.Left - 2f, r.Top - 2f, r.Width + 4f, r.Height + 4f), AntialiasMode.Aliased);
                            ctx.Canvas.DrawTextLayout(origin, wordLayout, litBrush, DrawTextOptions.None);
                            ctx.Canvas.PopAxisAlignedClip();
                        }
                    }
                }
            }
        }
        finally
        {
            ctx.Canvas.EndDraw();
            ctx.Canvas.Target = prevTarget;
            ctx.Canvas.Transform = prevTransform;
            ctx.Canvas.BeginDraw();
        }

        _celSprite = sprite;
        _celSpriteW = pxW;
        _celSpriteH = pxH;
    }

    private void DrawContextLine(in D2DRenderContext ctx, string text, float w, float h, float cx, float cy, float driftX, float driftY, float sizeScale, float opacity, bool isCel)
    {
        EnsureFallbackFormats(ctx.DWrite, h);
        float ctxSize = Math.Clamp(h * 0.032f, 18f, 28f) * Math.Clamp(sizeScale * 0.90f, 0.7f, 1.35f);
        float ctxW = w * 0.80f;

        if (_cachedCtxLayout is null || !string.Equals(text, _cachedCtxText, StringComparison.Ordinal) ||
            Math.Abs(ctxSize - _cachedCtxSize) > 1f || Math.Abs(ctxW - _cachedCtxW) > 4f)
        {
            _cachedCtxLayout?.Dispose();
            _cachedCtxFmt?.Dispose();
            _cachedCtxText = text;
            _cachedCtxSize = ctxSize;
            _cachedCtxW = ctxW;
            string ctxFam = ctx.Fonts?.PickFamilyForText(text, isDisplay: false) ?? BundledFonts.AsciiMono;
            _cachedCtxFmt = ctx.Fonts?.CreateFormat(ctxFam, ctxSize, FontWeight.Medium, TextAlignment.Center, ParagraphAlignment.Near, WordWrapping.Wrap);
            _cachedCtxLayout = ctx.DWrite.CreateTextLayout(text, _cachedCtxFmt ?? _contextFormat!, ctxW, 88f);
        }

        _ctxShadowBrush ??= ctx.Canvas.CreateSolidColorBrush(new Color4(0.02f, 0.02f, 0.04f, 0.8f));
        _ctxTextBrush ??= ctx.Canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 0.76f));
        _ctxShadowBrush.Color = new Color4(0.02f, 0.02f, 0.04f, (isCel ? 0.90f : 0.60f) * opacity);
        _ctxTextBrush.Color = new Color4(1f, 1f, 1f, (isCel ? 0.76f : 0.72f) * opacity);

        float ctxY = Math.Min(h - 96f, cy + h * 0.16f + driftY * 0.4f);
        var origin = new Vector2(cx - ctxW * 0.5f + driftX * 0.4f, ctxY);
        ctx.Canvas.DrawTextLayout(origin + new Vector2(2f, 2f), _cachedCtxLayout, _ctxShadowBrush, DrawTextOptions.None);
        ctx.Canvas.DrawTextLayout(origin, _cachedCtxLayout, _ctxTextBrush, DrawTextOptions.None);
    }

    private void BuildNeonBlockPixels(string word, float viewportW, float cx, float cy, float sizeScale, GlyphAtlas atlas)
    {
        string upper = word.ToUpperInvariant();
        if (upper.Length > 14) upper = upper[..14];

        float baseCellW = atlas.CellWidth * 0.82f;
        float baseCellH = atlas.CellHeight * 0.82f;
        float rawStepX = baseCellW * 0.96f;
        float rawStepY = baseCellH * 0.92f;
        float rawTotalW = upper.Length * (6f * rawStepX) - rawStepX;

        float maxW = viewportW * 0.82f;
        float fit = rawTotalW > maxW ? maxW / rawTotalW : Math.Min(1.75f, (maxW * 0.72f) / Math.Max(1f, rawTotalW));
        float scale = fit * sizeScale;
        if (rawTotalW * scale > maxW) scale = maxW / rawTotalW;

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
                    if ((bits & (1 << (4 - c))) == 0) continue;
                    _neonPixels.Add(new BlockPixel
                    {
                        TargetX = gx + c * stepX,
                        TargetY = startY + r * stepY,
                        SpawnOffsetY = (70f + rng.NextSingle() * 140f) * Math.Clamp(scale, 0.6f, 1.4f),
                        DelayFraction = charBias + rng.NextSingle() * 0.16f,
                        CrumbleSpeed = 90f + rng.NextSingle() * 150f,
                        DriftX = (rng.NextSingle() - 0.5f) * 38f,
                        CellW = drawW,
                        CellH = drawH,
                        Row = r,
                        Glyph = RainChars[rng.Next(RainChars.Length)]
                    });
                }
            }
        }
    }

    private static float frameVert(in D2DRenderContext ctx) => ctx.Frame.LyricVerticalPosition;

    private IDWriteTextFormat EnsureFallbackAndGet(IDWriteFactory dwrite, float h)
    {
        EnsureFallbackFormats(dwrite, h);
        return _fallbackFormat!;
    }

    private void EnsureFallbackFormats(IDWriteFactory dwrite, float h)
    {
        if (_fallbackFormat is null)
        {
            _fallbackFormat = dwrite.CreateTextFormat("Segoe UI", null, FontWeight.Bold, FontStyle.Normal, FontStretch.Normal, Math.Clamp(h * 0.105f, 48f, 110f), "");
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
        _celSprite?.Dispose(); _celSprite = null;
        _celWordLayout?.Dispose(); _celWordLayout = null;
        _celWordFmt?.Dispose(); _celWordFmt = null;
        _cachedCtxLayout?.Dispose(); _cachedCtxLayout = null;
        _cachedCtxFmt?.Dispose(); _cachedCtxFmt = null;
        _ctxShadowBrush?.Dispose(); _ctxShadowBrush = null;
        _ctxTextBrush?.Dispose(); _ctxTextBrush = null;
        _fallbackFormat?.Dispose();
        _contextFormat?.Dispose();
        _fallbackFormat = null;
        _contextFormat = null;
    }
}
