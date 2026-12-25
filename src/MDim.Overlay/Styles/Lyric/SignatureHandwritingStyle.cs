using System.Numerics;
using MDim.Core.Lyrics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using MDim.Overlay.Rendering.Handwriting;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using AlphaMode = Vortice.DCommon.AlphaMode;
using PixelFormat = Vortice.DCommon.PixelFormat;

namespace MDim.Overlay.Styles.Lyric;

/// <summary>
/// Clean, silky signature-pen handwriting (Sacramento cursive for English, Mandali for Telugu, Kalam for Hindi).
/// No heavy neon blur! Uses:
/// - Background Zhang-Suen centre-line pre-tracing for upcoming lines (0 ms stall on line change)
/// - 2 persistent cached ink bitmaps (soft shadow + crisp signature ink) drawn incrementally
/// - Pre-rendered radial pen-tip sprite (zero per-frame gradient, blur, or brush allocations)
/// - Smooth hand easing, subtle tempo drift, dead-center work-area placement, instant seek/pause reset.
/// </summary>
public sealed class SignatureHandwritingStyle : ID2DLyricStyle, IDisposable
{
    public string Id => "handwriting";
    public string DisplayName => "Handwriting";
    public string Description => "Smooth signature-pen handwriting with background stroke pre-tracing.";
    public bool IsAnimated => true;
    public LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;

    public bool AllowSyncTrace { get; set; }

    private readonly ZhangSuenTracer _tracer = new();
    private readonly List<TracedWord> _words = [];

    private ID2D1Bitmap1? _inkBmp;
    private ID2D1Bitmap1? _shadowBmp;
    private ID2D1Bitmap1? _penSprite;
    private ID2D1SolidColorBrush? _inkBrush;
    private ID2D1SolidColorBrush? _shadowBrush;
    private ID2D1SolidColorBrush? _penBrush;
    private ID2D1StrokeStyle? _roundStroke;

    private int _bmpPxW;
    private int _bmpPxH;
    private float _bmpDpi;
    private float _currentSize = 110f;

    private int _activeLineIndex = int.MinValue;
    private string _activeLineText = string.Empty;
    private double _activeLineStart;
    private double _activeLineEnd;
    private double _lastSongTime = -999;
    private int _pretracedUpToLine = -1;
    private IReadOnlyList<LyricLine>? _lastLinesRef;

    private Vector2 _driftDir = new(0.85f, -0.35f);
    private Vector2 _driftPos = Vector2.Zero;
    private bool _phrasePending;
    private bool _disposed;

    public void Render(in D2DRenderContext ctx)
    {
        var frame = ctx.Frame;
        if (frame.Lines is not { Count: > 0 } lines)
            return;

        EnsureResources(ctx.Canvas, frame.ViewportWidth, frame.ViewportHeight, frame.DpiScale);
        if (_inkBmp is null || _shadowBmp is null || _penSprite is null || _roundStroke is null)
            return;

        // Queue upcoming lines for background Zhang-Suen pre-tracing whenever lyrics change or advance.
        if (!ReferenceEquals(lines, _lastLinesRef))
        {
            _lastLinesRef = lines;
            _pretracedUpToLine = -1;
        }
        PretraceUpcoming(lines, Math.Max(0, frame.CurrentLineIndex), frame.ViewportWidth, frame.LyricSizeScale, ctx.DWrite, ctx.Fonts);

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

        if (lineChanged || _phrasePending)
        {
            PreparePhrase(ctx, current, frame.CurrentLineIndex, cx, cy, allowSyncTrace: AllowSyncTrace);
        }
        else if (seekedBack)
        {
            ClearInkBuffers(ctx.Canvas);
            foreach (var tw in _words)
                tw.DrawnCount = 0;
        }

        _lastSongTime = frame.SongPositionSeconds;

        // Update cached ink brush color cleanly without allocating.
        var inkRgb = RgbColor.Lerp(frame.Color0, RgbColor.White, 0.78f);
        _inkBrush!.Color = new Color4(inkRgb.Rf, inkRgb.Gf, inkRgb.Bf, 1f);
        _penBrush!.Color = new Color4(frame.Color0.Rf, frame.Color0.Gf, frame.Color0.Bf, 1f);

        float k = _currentSize / 150f;
        double t = frame.SongPositionSeconds;
        Vector2? penTip = null;

        for (int i = 0; i < _words.Count; i++)
        {
            var tw = _words[i];
            if (tw.Points.Length == 0)
                continue;

            double dur = Math.Max(0.18, tw.WordEnd - tw.WordStart);
            float p = (float)Math.Clamp((t - tw.WordStart) / dur, 0.0, 1.0);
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

        // Smooth tempo-coupled drift (stops when motion is Off).
        float motionK = TextMotionHelper.IntensityScale(frame.MotionIntensity);
        if (motionK > 0f)
        {
            float bpm = Math.Clamp(frame.SongTempoFactor * 94f, 55f, 155f);
            float dtMs = Math.Clamp(frame.DeltaSeconds * 1000f, 0f, 50f);
            _driftPos += new Vector2(_driftDir.X * bpm * 0.00018f * dtMs, _driftDir.Y * bpm * 0.00010f * dtMs) * motionK;
            _driftPos.X = Math.Clamp(_driftPos.X, -22f, 22f);
            _driftPos.Y = Math.Clamp(_driftPos.Y, -12f, 12f);
        }
        else
        {
            _driftPos = Vector2.Zero;
        }

        // Smooth enter & exit dissolve (never pops!).
        double totalLineDur = Math.Max(0.8, _activeLineEnd - _activeLineStart);
        float fadeIn = (float)Math.Clamp((t - _activeLineStart) / 0.22, 0.0, 1.0);
        float fadeOut = (float)Math.Clamp((_activeLineEnd - t) / Math.Min(0.45, totalLineDur * 0.25), 0.0, 1.0);
        float fade = Math.Min(fadeIn, Math.Max(0f, fadeOut));
        if (fade <= 0.01f && t <= _activeLineEnd + 0.05) fade = 1f;
        fade *= Math.Clamp(frame.LyricOpacity, 0f, 1f);
        if (fade <= 0.005f) return;

        // Subtle <= 3% bass pulse on the whole signature line.
        float bassScale = TextMotionHelper.BassLineScale(frame.BassLevel, frame.MotionIntensity);
        var prevT = ctx.Canvas.Transform;
        ctx.Canvas.Transform =
            Matrix3x2.CreateScale(bassScale, bassScale, new Vector2(cx + _driftPos.X, cy + _driftPos.Y)) *
            Matrix3x2.CreateTranslation(_driftPos) *
            prevT;

        try
        {
            var dest = new Rect(0f, 0f, w, h);
            // 1) Soft shadow bitmap blit (offset down-right for crisp readability on any wallpaper)
            ctx.Canvas.DrawBitmap(_shadowBmp, 0.42f * fade, InterpolationMode.Linear, new Rect(0f, 0f, w, h), Matrix4x4.CreateTranslation(2.5f, 3.5f, 0f));
            // 1b) Whisper-soft ambient halo pass (zero blur cost — slightly offset low-alpha ink pass)
            ctx.Canvas.DrawBitmap(_inkBmp, 0.16f * fade, InterpolationMode.Linear, new Rect(0f, 0f, w, h), Matrix4x4.CreateTranslation(-1.2f, -1.0f, 0f));
            // 2) Clean crisp signature ink bitmap blit (ZERO per-frame GaussianBlur!)
            ctx.Canvas.DrawBitmap(_inkBmp, Math.Clamp(fade * Math.Clamp(frame.Brightness, 0.4f, 1.2f), 0f, 1f), InterpolationMode.Linear);

            // 3) Pre-rendered pen-tip flare sprite (exact same DPI as target, zero clipping!)
            if (penTip is { } tip)
            {
                float r = Math.Max(14f, _currentSize * 0.14f);
                var tipTransform = Matrix4x4.CreateScale(r / 32f, r / 32f, 1f) * Matrix4x4.CreateTranslation(tip.X - r, tip.Y - r, 0f);
                ctx.Canvas.DrawBitmap(_penSprite, 0.90f * fade, InterpolationMode.Linear, new Rect(0f, 0f, 64f, 64f), tipTransform);
            }
        }
        finally
        {
            ctx.Canvas.Transform = prevT;
        }
    }

    private static float ComputeBaseSize(LyricLine line, float viewportW, float sizeScale)
    {
        int wordCount = line.Words is { Count: > 0 } wl
            ? wl.Count
            : line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        float punchBoost = wordCount <= 2 ? 1.16f : (line.Text.Length <= 14 ? 1.08f : 1.0f);
        return Math.Min(198f, viewportW / 5.2f) * Math.Clamp(sizeScale, 0.5f, 1.8f) * punchBoost;
    }

    private void PretraceUpcoming(
        IReadOnlyList<LyricLine> lines,
        int fromIdx,
        float viewportW,
        float sizeScale,
        IDWriteFactory dwrite,
        BundledFonts? fonts)
    {
        int targetIdx = Math.Min(lines.Count - 1, fromIdx + 3);
        if (targetIdx <= _pretracedUpToLine)
            return;

        // Group queued words by the exact rounded font size PreparePhrase will request so cache lookups hit 100%.
        var bySize = new Dictionary<int, List<string>>();
        for (int i = Math.Max(0, _pretracedUpToLine + 1); i <= targetIdx; i++)
        {
            var l = lines[i];
            if (string.IsNullOrWhiteSpace(l.Text)) continue;
            int rounded = (int)MathF.Round(ComputeBaseSize(l, viewportW, sizeScale));
            if (!bySize.TryGetValue(rounded, out var list))
            {
                list = [];
                bySize[rounded] = list;
            }
            if (l.Words is { Count: > 0 } wl)
                foreach (var wd in wl) list.Add(wd.Text);
            else
                list.AddRange(l.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
        _pretracedUpToLine = targetIdx;
        foreach (var (sz, words) in bySize)
            _tracer.QueuePretrace(words, sz, dwrite, fonts);
    }

    private void PreparePhrase(in D2DRenderContext ctx, LyricLine line, int lineIdx, float cx, float cy, bool allowSyncTrace)
    {
        _activeLineIndex = lineIdx;
        _activeLineText = line.Text;
        _activeLineStart = line.Time;
        _words.Clear();
        ClearInkBuffers(ctx.Canvas);
        _phrasePending = false;

        float angle = (float)((lineIdx * 2.39996) % (Math.PI * 2.0));
        _driftDir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        _driftPos = Vector2.Zero;

        var rawWords = line.Words is { Count: > 0 } wl
            ? wl
            : LyricsTimeline.WithEstimatedWords([line])[0].Words ?? [];

        if (rawWords.Count == 0)
            return;

        // Short punchy phrases auto-scale up cleanly; long lines shrink to fit 82% width.
        float baseSize = ComputeBaseSize(line, ctx.Frame.ViewportWidth, ctx.Frame.LyricSizeScale);

        // Grab cached strokes instantly; if any word is not yet pre-traced, kick off background trace without stalling the frame!
        var traced = new List<TracedWord>(rawWords.Count);
        var missing = new List<string>();
        foreach (var rw in rawWords)
        {
            string txt = rw.Text.Trim();
            if (txt.Length == 0) continue;

            if (_tracer.TryGetCached(txt, baseSize, out var hit))
                traced.Add(hit);
            else
                missing.Add(txt);
        }

        if (missing.Count > 0)
        {
            if (allowSyncTrace && _words.Count == 0 && missing.Count <= 6)
            {
                // Only allowed in offline preview / first synchronous frame.
                foreach (var rw in rawWords)
                {
                    string txt = rw.Text.Trim();
                    if (txt.Length == 0) continue;
                    traced.Add(_tracer.TraceWord(txt, baseSize, ctx.DWrite, ctx.Fonts));
                }
            }
            else
            {
                _tracer.QueuePretrace(missing, baseSize, ctx.DWrite, ctx.Fonts);
                _phrasePending = true;
                return;
            }
        }

        // Fit strictly inside 82% width by uniform scale factor (NO re-tracing needed!).
        float gap = baseSize * 0.28f;
        float rawTotalW = traced.Sum(t => t.Advance) + Math.Max(0, traced.Count - 1) * gap;
        float maxW = ctx.Frame.ViewportWidth * 0.82f;
        float fit = rawTotalW > maxW && rawTotalW > 1f ? maxW / rawTotalW : 1f;

        _currentSize = baseSize * fit;
        float totalW = rawTotalW * fit;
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

            if (fit < 0.999f)
            {
                for (int pi = 0; pi < tw.Points.Length; pi++)
                {
                    var p = tw.Points[pi];
                    tw.Points[pi] = new PenPoint(p.X * fit, p.Y * fit, p.IsMoveTo);
                }
            }

            tw.OffsetX = cursorX - tw.Pad * fit;
            tw.OffsetY = cy - (tw.Height * fit) * 0.54f;
            tw.WordStart = wInfo.Time;
            tw.WordEnd = wInfo.GetEffectiveEnd(wEnd);
            tw.DrawnCount = 0;

            cursorX += (tw.Advance + gap) * fit;
            rawIdx++;
            _words.Add(tw);
        }

        _activeLineEnd = line.EndTime ?? (_words.Count > 0 ? _words[^1].WordEnd + 0.85 : line.Time + 3.0);
    }

    private void InkWordIncremental(ID2D1DeviceContext canvas, TracedWord word, int from, int to, float k)
    {
        var previousTarget = canvas.Target;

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

        // Refined fountain-pen / signature stroke width (no neon bloom!)
        float strokeW = Math.Max(2.8f, 4.4f * k);
        float shadowW = Math.Max(4.2f, 6.2f * k);

        canvas.Target = _shadowBmp;
        canvas.DrawGeometry(geom, _shadowBrush!, shadowW, _roundStroke);

        canvas.Target = _inkBmp;
        canvas.DrawGeometry(geom, _inkBrush!, strokeW, _roundStroke);

        canvas.Target = previousTarget;
        word.DrawnCount = Math.Max(word.DrawnCount, to);
    }

    private void ClearInkBuffers(ID2D1DeviceContext canvas)
    {
        var prev = canvas.Target;
        var clear = new Color4(0f, 0f, 0f, 0f);
        canvas.Target = _shadowBmp;
        canvas.Clear(clear);
        canvas.Target = _inkBmp;
        canvas.Clear(clear);
        canvas.Target = prev;
    }

    private void EnsureResources(ID2D1DeviceContext canvas, float logicalW, float logicalH, float dpiScale)
    {
        int pxW = Math.Max(1, (int)MathF.Ceiling(logicalW * dpiScale));
        int pxH = Math.Max(1, (int)MathF.Ceiling(logicalH * dpiScale));
        float dpi = 96f * dpiScale;

        if (_inkBmp is not null && pxW == _bmpPxW && pxH == _bmpPxH && Math.Abs(dpi - _bmpDpi) < 0.1f)
            return;

        DisposeResources();
        _bmpPxW = pxW;
        _bmpPxH = pxH;
        _bmpDpi = dpi;

        var props = new BitmapProperties1(
            new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied),
            dpi,
            dpi,
            BitmapOptions.Target);

        _inkBmp = canvas.CreateBitmap(new SizeI(pxW, pxH), IntPtr.Zero, 0, props);
        _shadowBmp = canvas.CreateBitmap(new SizeI(pxW, pxH), IntPtr.Zero, 0, props);

        _inkBrush = canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f));
        _shadowBrush = canvas.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 1f));
        _penBrush = canvas.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f));

        // Pre-render the pen-tip radial sprite ONCE at matching target DPI (64x64 DIPs)!
        int spPx = Math.Max(64, (int)MathF.Ceiling(64f * dpiScale));
        _penSprite = canvas.CreateBitmap(
            new SizeI(spPx, spPx),
            IntPtr.Zero,
            0,
            new BitmapProperties1(
                new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied),
                dpi, dpi,
                BitmapOptions.Target));

        var prevTarget = canvas.Target;
        canvas.Target = _penSprite;
        canvas.Clear(new Color4(0f, 0f, 0f, 0f));
        GradientStop[] stops =
        [
            new(0.00f, new Color4(1f, 1f, 1f, 1.00f)),
            new(0.24f, new Color4(1f, 1f, 1f, 0.68f)),
            new(0.55f, new Color4(1f, 1f, 1f, 0.20f)),
            new(1.00f, new Color4(1f, 1f, 1f, 0.00f))
        ];
        using (var sc = canvas.CreateGradientStopCollection(stops, Gamma.Linear, ExtendMode.Clamp))
        using (var rb = canvas.CreateRadialGradientBrush(new RadialGradientBrushProperties(new Vector2(32f, 32f), Vector2.Zero, 30f, 30f), sc))
            canvas.FillEllipse(new Ellipse(new Vector2(32f, 32f), 30f, 30f), rb);
        canvas.Target = prevTarget;

        using var factory = canvas.Factory;
        _roundStroke = factory.CreateStrokeStyle(new StrokeStyleProperties
        {
            StartCap = CapStyle.Round,
            EndCap = CapStyle.Round,
            LineJoin = LineJoin.Round
        });

        _activeLineIndex = int.MinValue;
    }

    private void DisposeResources()
    {
        _inkBmp?.Dispose();
        _shadowBmp?.Dispose();
        _penSprite?.Dispose();
        _inkBrush?.Dispose();
        _shadowBrush?.Dispose();
        _penBrush?.Dispose();
        _roundStroke?.Dispose();
        _inkBmp = null;
        _shadowBmp = null;
        _penSprite = null;
        _inkBrush = null;
        _shadowBrush = null;
        _penBrush = null;
        _roundStroke = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        DisposeResources();
        _tracer.Dispose();
    }
}
