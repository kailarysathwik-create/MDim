using System.Numerics;
using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using MDim.Overlay.Rendering.Handwriting;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using AlphaMode = Vortice.DCommon.AlphaMode;
using PixelFormat = Vortice.DCommon.PixelFormat;

namespace MDim.Overlay.Styles.Lyric;

/// <summary>
/// Cinematic 3-layer live neon handwriting ported natively from the MDim neon prototype:
/// - Zhang-Suen centre-line stroke tracing for BOTH English (Sacramento) and Telugu/Hindi (Mandali/Kalam)
/// - 3 persistent GPU offscreen layers (offset glowing under-reflection, blurred primary neon glow, crisp white core)
/// - Incremental ink() draws only newly revealed pen segments per frame (ultra-low CPU!)
/// - Real Direct2D GaussianBlur compositing, tempo-synced slow drift, beat pulse, glowing pen tip, and smooth cross-fade
/// - Centered directly on the monitor work area with instant pause / seek / offset reset.
/// </summary>
public sealed class NeonHandwritingLyricStyle : ID2DLyricStyle, IDisposable
{
    public string Id => "neon-handwriting";
    public string DisplayName => "Neon Handwriting";
    public string Description => "Live 3-layer neon pen writing with offset glow, drift, and pulse (EN/TE/HI).";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;

    private readonly ZhangSuenTracer _tracer = new();
    private readonly List<TracedWord> _words = [];

    private ID2D1Bitmap1? _underBmp;
    private ID2D1Bitmap1? _glowBmp;
    private ID2D1Bitmap1? _coreBmp;
    private GaussianBlur? _underBlur;
    private GaussianBlur? _glowBlur;
    private GaussianBlur? _coreBlur;
    private ID2D1StrokeStyle? _roundStroke;

    private int _bmpPxW;
    private int _bmpPxH;
    private float _bmpDpi;
    private float _logicalW;
    private float _logicalH;
    private float _currentSize = 110f;

    private int _activeLineIndex = int.MinValue;
    private string _activeLineText = string.Empty;
    private double _activeLineStart;
    private double _activeLineEnd;
    private double _lastSongTime = -999;

    private Vector2 _driftDir = new(0.85f, -0.35f);
    private Vector2 _driftPos = Vector2.Zero;
    private RgbColor _pal0;
    private RgbColor _pal1;
    private int _paletteCycle;
    private bool _disposed;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        if (frame.Lines is not { Count: > 0 } lines)
            return;

        EnsureLayers(ctx.Canvas, frame.ViewportWidth, frame.ViewportHeight, frame.DpiScale);
        if (_underBmp is null || _glowBmp is null || _coreBmp is null || _roundStroke is null)
            return;

        var current = frame.CurrentLine;
        if (current is null || string.IsNullOrWhiteSpace(current.Text))
            return;

        float w = frame.ViewportWidth;
        float h = frame.ViewportHeight;
        float cx = frame.WorkAreaCenterX > 0 ? frame.WorkAreaCenterX : w * 0.5f;
        float cy = (frame.WorkAreaCenterY > 0 ? frame.WorkAreaCenterY : h * 0.5f)
                   + frame.LyricVerticalPosition * (h * 0.30f);

        bool seekedBack = frame.SongPositionSeconds + 0.05 < _lastSongTime;
        bool lineChanged = frame.CurrentLineIndex != _activeLineIndex ||
                           !string.Equals(current.Text, _activeLineText, StringComparison.Ordinal);

        if (lineChanged)
        {
            PreparePhrase(ctx, current, frame.CurrentLineIndex, cx, cy);
        }
        else if (seekedBack)
        {
            // Instant reset on seek/offset backwards: wipe layers and re-ink to exact song time.
            ClearLayers(ctx.Canvas);
            foreach (var tw in _words)
                tw.DrawnCount = 0;
        }

        _lastSongTime = frame.SongPositionSeconds;

        // Advance hand-eased ink incrementally on the 3 persistent GPU layers.
        Vector2? penTip = null;
        float k = _currentSize / 150f;
        double t = frame.SongPositionSeconds;

        for (int i = 0; i < _words.Count; i++)
        {
            var tw = _words[i];
            double dur = Math.Max(0.18, tw.WordEnd - tw.WordStart);
            float p = (float)Math.Clamp((t - tw.WordStart) / dur, 0.0, 1.0);
            // Smooth hand easing matching prototype: p*0.55 + smoothstep*0.45
            float eased = p * 0.55f + (p * p * (3f - 2f * p)) * 0.45f;
            int targetCount = (int)MathF.Floor(eased * tw.Points.Length);

            if (targetCount > tw.DrawnCount)
                InkWordIncremental(ctx.Canvas, tw, tw.DrawnCount, targetCount, k);

            if (p > 0f && p < 1f && targetCount > 0 && targetCount <= tw.Points.Length)
            {
                var pt = tw.Points[targetCount - 1];
                penTip = new Vector2(tw.OffsetX + pt.X, tw.OffsetY + pt.Y);
            }
        }

        // Slow tempo-coupled drift (stops automatically when motion is Off).
        float motionK = TextMotionHelper.IntensityScale(frame.MotionIntensity);
        if (motionK > 0f)
        {
            float bpm = Math.Clamp(frame.SongTempoFactor * 96f, 55f, 160f);
            float dtMs = Math.Clamp(frame.DeltaSeconds * 1000f, 0f, 50f);
            _driftPos += new Vector2(_driftDir.X * bpm * 0.00022f * dtMs, _driftDir.Y * bpm * 0.00012f * dtMs) * motionK;
            _driftPos.X = Math.Clamp(_driftPos.X, -28f, 28f);
            _driftPos.Y = Math.Clamp(_driftPos.Y, -16f, 16f);
        }
        else
        {
            _driftPos = Vector2.Zero;
        }

        // Smooth fade-in and fade-out at line boundaries (never pops!).
        double totalLineDur = Math.Max(0.8, _activeLineEnd - _activeLineStart);
        float fadeIn = (float)Math.Clamp((t - _activeLineStart) / 0.22, 0.0, 1.0);
        float fadeOut = (float)Math.Clamp((_activeLineEnd - t) / Math.Min(0.50, totalLineDur * 0.28), 0.0, 1.0);
        float fade = Math.Min(fadeIn, Math.Max(0f, fadeOut));
        if (t > _activeLineEnd) fade = 0f;
        // Keep fully visible while holding on last frame if caller holds timestamp on word end.
        if (fade <= 0.01f && t <= _activeLineEnd + 0.05) fade = 1f;

        float pulse = MathF.Pow(Math.Clamp(frame.BassLevel, 0f, 1f), 1.4f);
        float power = Math.Clamp(frame.Brightness, 0.2f, 1.5f);

        // Composite the 3 blurred GPU layers:
        // 1) Offset secondary reflection underneath (the signature floating neon look!)
        var underOffset = new Vector2(_driftPos.X + 7f, _driftPos.Y + _currentSize * 0.11f);
        CompositeBlurredLayer(ctx.Canvas, _underBlur!, _underBmp, underOffset, (0.48f + pulse * 0.28f) * fade * power);

        // 2) Wide glowing primary neon layer
        CompositeBlurredLayer(ctx.Canvas, _glowBlur!, _glowBmp, _driftPos, (0.85f + pulse * 0.15f) * fade * power);

        // 3) Crisp white filament core layer
        CompositeBlurredLayer(ctx.Canvas, _coreBlur!, _coreBmp, _driftPos, 1.0f * fade);

        // Smooth velvety radial-gradient pen-tip flare leading the active stroke (zero hard circle edges!).
        if (penTip is { } tip)
        {
            var p = tip + _driftPos;
            float rFlare = Math.Max(26f, _currentSize * 0.26f);

            GradientStop[] flareStops =
            [
                new(0.00f, new Color4(1f, 1f, 1f, 1.00f * fade)),
                new(0.18f, new Color4(1f, 1f, 1f, 0.82f * fade)),
                new(0.36f, new Color4(_pal0.Rf, _pal0.Gf, _pal0.Bf, 0.52f * fade)),
                new(0.68f, new Color4(_pal0.Rf, _pal0.Gf, _pal0.Bf, 0.14f * fade)),
                new(1.00f, new Color4(_pal0.Rf, _pal0.Gf, _pal0.Bf, 0.00f))
            ];

            using var stopCol = ctx.Canvas.CreateGradientStopCollection(flareStops, Gamma.Linear, ExtendMode.Clamp);
            using var flare = ctx.Canvas.CreateRadialGradientBrush(
                new RadialGradientBrushProperties(p, Vector2.Zero, rFlare, rFlare),
                stopCol);
            ctx.Canvas.FillEllipse(new Ellipse(p, rFlare, rFlare), flare);
        }
    }

    private void PreparePhrase(in D2DRenderContext ctx, LyricLine line, int lineIdx, float cx, float cy)
    {
        _activeLineIndex = lineIdx;
        _activeLineText = line.Text;
        _activeLineStart = line.Time;
        _words.Clear();
        ClearLayers(ctx.Canvas);

        // Blend user album palette nicely with crisp contrast pair so under-glow always pops.
        _pal0 = ctx.Frame.Color0;
        _pal1 = ctx.Frame.Color1;
        if (_pal0 == _pal1)
        {
            (_pal0, _pal1) = (_paletteCycle++ % 3) switch
            {
                0 => (new RgbColor(53, 242, 255), new RgbColor(255, 47, 179)),
                1 => (new RgbColor(255, 210, 63), new RgbColor(123, 77, 255)),
                _ => (new RgbColor(141, 255, 106), new RgbColor(47, 139, 255))
            };
        }

        // Gentle deterministic drift angle per line.
        float angle = (float)((lineIdx * 2.39996) % (Math.PI * 2.0));
        _driftDir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        _driftPos = Vector2.Zero;

        var rawWords = line.Words is { Count: > 0 } wl
            ? wl
            : LyricsTimeline.WithEstimatedWords([line])[0].Words ?? [];

        if (rawWords.Count == 0)
            return;

        float sizeScale = Math.Clamp(ctx.Frame.LyricSizeScale, 0.5f, 1.8f);
        float size = Math.Min(195f, ctx.Frame.ViewportWidth / 5.4f) * sizeScale;

        // First measure at candidate size and auto-shrink to fit 82% width (never shifts while writing!).
        var traced = new List<TracedWord>(rawWords.Count);
        float gap = size * 0.28f;
        float totalW = 0f;

        for (int i = 0; i < rawWords.Count; i++)
        {
            string txt = rawWords[i].Text.Trim();
            if (txt.Length == 0) continue;
            var tw = _tracer.TraceWord(txt, size, ctx.DWrite, ctx.Fonts);
            traced.Add(tw);
            totalW += tw.Advance;
        }
        totalW += Math.Max(0, traced.Count - 1) * gap;

        float maxW = ctx.Frame.ViewportWidth * 0.82f;
        if (totalW > maxW && totalW > 1f)
        {
            size *= maxW / totalW;
            traced.Clear();
            gap = size * 0.28f;
            totalW = 0f;
            for (int i = 0; i < rawWords.Count; i++)
            {
                string txt = rawWords[i].Text.Trim();
                if (txt.Length == 0) continue;
                var tw = _tracer.TraceWord(txt, size, ctx.DWrite, ctx.Fonts);
                traced.Add(tw);
                totalW += tw.Advance;
            }
            totalW += Math.Max(0, traced.Count - 1) * gap;
        }

        _currentSize = size;
        float cursorX = cx - totalW * 0.5f;

        int rawIdx = 0;
        foreach (var tw in traced)
        {
            while (rawIdx < rawWords.Count && string.IsNullOrWhiteSpace(rawWords[rawIdx].Text))
                rawIdx++;

            var wInfo = rawWords[Math.Min(rawIdx, rawWords.Count - 1)];
            double wEnd = rawIdx + 1 < rawWords.Count
                ? rawWords[rawIdx + 1].Time
                : (line.EndTime ?? (wInfo.Time + 0.85));

            tw.OffsetX = cursorX - tw.Pad;
            tw.OffsetY = cy - tw.Height * 0.54f;
            tw.WordStart = wInfo.Time;
            tw.WordEnd = wInfo.GetEffectiveEnd(wEnd);
            tw.DrawnCount = 0;

            cursorX += tw.Advance + gap;
            rawIdx++;
            _words.Add(tw);
        }

        _activeLineEnd = line.EndTime ?? (_words.Count > 0 ? _words[^1].WordEnd + 0.85 : line.Time + 3.0);
        UpdateBlurSigmas(size / 150f);
    }

    private void InkWordIncremental(ID2D1DeviceContext canvas, TracedWord word, int from, int to, float k)
    {
        var previousTarget = canvas.Target;

        // Build one contiguous ID2D1PathGeometry for the newly added slice of strokes (zero joint dots!).
        using var factory = canvas.Factory;
        using var geom = factory.CreatePathGeometry();
        using (var sink = geom.Open())
        {
            bool open = false;
            bool any = false;
            for (int i = from; i < to && i < word.Points.Length; i++)
            {
                var p = word.Points[i];
                var pt = new Vector2(word.OffsetX + p.X, word.OffsetY + p.Y);
                if (p.IsMoveTo || !open)
                {
                    // Stitch cleanly back to previous point if resuming mid-stroke across frames!
                    if (open)
                        sink.EndFigure(FigureEnd.Open);

                    if (!p.IsMoveTo && i > 0)
                    {
                        var prev = word.Points[i - 1];
                        sink.BeginFigure(new Vector2(word.OffsetX + prev.X, word.OffsetY + prev.Y), FigureBegin.Hollow);
                        sink.AddLine(pt);
                    }
                    else
                    {
                        sink.BeginFigure(pt, FigureBegin.Hollow);
                    }
                    open = true;
                }
                else
                {
                    sink.AddLine(pt);
                }
                any = true;
            }
            if (open)
                sink.EndFigure(FigureEnd.Open);
            sink.Close();

            if (!any)
            {
                word.DrawnCount = Math.Max(word.DrawnCount, to);
                return;
            }
        }

        // 1) Under-reflection layer (secondary colour)
        canvas.Target = _underBmp;
        using (var bUnder = canvas.CreateSolidColorBrush(new Color4(_pal1.Rf, _pal1.Gf, _pal1.Bf, 1f)))
            canvas.DrawGeometry(geom, bUnder, Math.Max(4.5f, 7.2f * k), _roundStroke);

        // 2) Primary neon glow layer
        canvas.Target = _glowBmp;
        using (var bGlow = canvas.CreateSolidColorBrush(new Color4(_pal0.Rf, _pal0.Gf, _pal0.Bf, 1f)))
            canvas.DrawGeometry(geom, bGlow, Math.Max(5.5f, 8.8f * k), _roundStroke);

        // 3) Crisp white filament core layer
        canvas.Target = _coreBmp;
        using (var bCore = canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f)))
            canvas.DrawGeometry(geom, bCore, Math.Max(2.0f, 3.2f * k), _roundStroke);

        canvas.Target = previousTarget;
        word.DrawnCount = Math.Max(word.DrawnCount, to);
    }

    private static void CompositeBlurredLayer(
        ID2D1DeviceContext canvas,
        GaussianBlur blur,
        ID2D1Bitmap1 sourceBmp,
        Vector2 offset,
        float opacity)
    {
        opacity = Math.Clamp(opacity, 0f, 1f);
        if (opacity <= 0.005f)
            return;

        blur.SetInput(0, sourceBmp, true);
        var prev = canvas.Transform;
        canvas.Transform = Matrix3x2.CreateTranslation(offset) * prev;

        // Draw blurred glow AND crisp unblurred base on top so tubes look glass-sharp with velvety bloom.
        if (opacity < 0.99f)
        {
            var lp = new LayerParameters1
            {
                ContentBounds = new Rect(-5000, -5000, 10000, 10000),
                MaskTransform = Matrix3x2.Identity,
                Opacity = opacity,
                LayerOptions = LayerOptions1.None
            };
            canvas.PushLayer(lp, null!);
            canvas.DrawImage(blur, new Vector2(0, 0), InterpolationMode.Linear, CompositeMode.SourceOver);
            canvas.PopLayer();
        }
        else
        {
            canvas.DrawImage(blur, new Vector2(0, 0), InterpolationMode.Linear, CompositeMode.SourceOver);
            canvas.DrawBitmap(sourceBmp, 1f, InterpolationMode.Linear);
        }

        canvas.Transform = prev;
    }

    private void ClearLayers(ID2D1DeviceContext canvas)
    {
        var prev = canvas.Target;
        var clear = new Color4(0f, 0f, 0f, 0f);

        canvas.Target = _underBmp;
        canvas.Clear(clear);
        canvas.Target = _glowBmp;
        canvas.Clear(clear);
        canvas.Target = _coreBmp;
        canvas.Clear(clear);

        canvas.Target = prev;
    }

    private void EnsureLayers(ID2D1DeviceContext canvas, float logicalW, float logicalH, float dpiScale)
    {
        int pxW = Math.Max(1, (int)MathF.Ceiling(logicalW * dpiScale));
        int pxH = Math.Max(1, (int)MathF.Ceiling(logicalH * dpiScale));
        float dpi = 96f * dpiScale;

        if (_underBmp is not null && pxW == _bmpPxW && pxH == _bmpPxH && Math.Abs(dpi - _bmpDpi) < 0.1f)
            return;

        DisposeLayers();
        _bmpPxW = pxW;
        _bmpPxH = pxH;
        _bmpDpi = dpi;
        _logicalW = logicalW;
        _logicalH = logicalH;

        var props = new BitmapProperties1(
            new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied),
            dpi,
            dpi,
            BitmapOptions.Target);

        _underBmp = canvas.CreateBitmap(new SizeI(pxW, pxH), IntPtr.Zero, 0, props);
        _glowBmp = canvas.CreateBitmap(new SizeI(pxW, pxH), IntPtr.Zero, 0, props);
        _coreBmp = canvas.CreateBitmap(new SizeI(pxW, pxH), IntPtr.Zero, 0, props);

        _underBlur = new GaussianBlur(canvas) { BorderMode = BorderMode.Soft, Optimization = GaussianBlurOptimization.Speed };
        _glowBlur = new GaussianBlur(canvas) { BorderMode = BorderMode.Soft, Optimization = GaussianBlurOptimization.Speed };
        _coreBlur = new GaussianBlur(canvas) { BorderMode = BorderMode.Soft, Optimization = GaussianBlurOptimization.Speed };

        using var factory = canvas.Factory;
        _roundStroke = factory.CreateStrokeStyle(new StrokeStyleProperties
        {
            StartCap = CapStyle.Round,
            EndCap = CapStyle.Round,
            LineJoin = LineJoin.Round
        });

        UpdateBlurSigmas(1f);
        _activeLineIndex = int.MinValue; // Force re-trace at new dimensions
    }

    private void UpdateBlurSigmas(float k)
    {
        k = Math.Clamp(k, 0.45f, 1.5f);
        if (_underBlur is not null) _underBlur.StandardDeviation = 12f * k;
        if (_glowBlur is not null) _glowBlur.StandardDeviation = 11f * k;
        if (_coreBlur is not null) _coreBlur.StandardDeviation = 1.6f * k;
    }

    private void DisposeLayers()
    {
        _underBlur?.Dispose();
        _glowBlur?.Dispose();
        _coreBlur?.Dispose();
        _underBmp?.Dispose();
        _glowBmp?.Dispose();
        _coreBmp?.Dispose();
        _roundStroke?.Dispose();
        _underBlur = null;
        _glowBlur = null;
        _coreBlur = null;
        _underBmp = null;
        _glowBmp = null;
        _coreBmp = null;
        _roundStroke = null;
    }

    internal static float FitFontSize(in D2DRenderContext ctx, string text, string family, float startSize, float maxW, int maxLines)
    {
        float size = startSize;
        while (size > 22f)
        {
            using var fmt = ctx.Fonts is not null
                ? ctx.Fonts.CreateFormat(family, size, FontWeight.SemiBold, TextAlignment.Center, ParagraphAlignment.Near, WordWrapping.Wrap)
                : ctx.DWrite.CreateTextFormat(family, null, FontWeight.SemiBold, FontStyle.Normal, FontStretch.Normal, size, "");
            using var layout = ctx.DWrite.CreateTextLayout(text, fmt, maxW, 500f);
            if (layout.Metrics.LineCount <= maxLines && layout.Metrics.Width <= maxW + 2f)
                return size;
            size -= 3f;
        }
        return size;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        DisposeLayers();
        _tracer.Dispose();
    }
}
