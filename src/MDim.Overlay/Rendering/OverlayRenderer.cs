using System.Diagnostics;
using MDim.Core.Audio;
using MDim.Core.Lyrics;
using MDim.Core.Media;
using MDim.Core.Objects;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Objects;
using MDim.Overlay.Rendering;
using MDim.Overlay.Styles.Light;
using MDim.Overlay.Styles.Lyric;
using MDim.Overlay.Styles.Lyric.Effects;
using MDim.Overlay.Windowing;

namespace MDim.Overlay.Rendering;

public sealed class OverlayRenderState
{
    public bool IsActive { get; set; } = true;
    public bool ShowGlow { get; set; } = true;
    public bool ShowLyrics { get; set; } = true;
    public bool AlbumArtFallbackWhenUnsynced { get; set; } = true;
    public bool LyricsOnDesktopOnly { get; set; } = true;
    public bool FocusDimEnabled { get; set; } = true;
    public float FocusDimIntensity { get; set; } = 0.40f;
    public bool FisheyeEnabled { get; set; } = true;
    public float FisheyeStrength { get; set; } = 0.35f;
    public bool NightModeActive { get; set; } = false;
    public float NightModeGlowScale { get; set; } = 1.80f;
    public int TrackGeneration { get; set; }
    public bool ShowObjects { get; set; } = true;
    public float ObjectIntensity { get; set; } = 0.7f;
    public AsciiElementPlacement AsciiElementPlacement { get; set; } = AsciiElementPlacement.BehindLyrics;
    public AsciiElementShape AsciiElementShape { get; set; } = AsciiElementShape.TrebleClef;
    public float AsciiElementIntensity { get; set; } = 0.72f;
    public float AsciiElementSizeScale { get; set; } = 1.0f;
    public float LyricVerticalPosition { get; set; } = -0.16f;
    public float LyricSizeScale { get; set; } = 1.18f;
    public MotionIntensity MotionIntensity { get; set; } = MotionIntensity.Calm;
    public VisualTheme VisualTheme { get; set; } = VisualTheme.Cel;
    public string LightStyleId { get; set; } = "flow";
    public string LyricStyleId { get; set; } = "big-line";
    public float Thickness { get; set; } = 32f;
    public float Brightness { get; set; } = 0.9f;
    public float Speed { get; set; } = 1.0f;
    public RgbColor Color0 { get; set; } = PalettePresets.DefaultTriplet.C0;
    public RgbColor Color1 { get; set; } = PalettePresets.DefaultTriplet.C1;
    public RgbColor Color2 { get; set; } = PalettePresets.DefaultTriplet.C2;
    public LyricDocument Lyrics { get; set; } = LyricDocument.Empty;
    public bool HasActiveTrack { get; set; }
    public string TrackTitle { get; set; } = string.Empty;
    public string TrackArtist { get; set; } = string.Empty;
    public byte[]? AlbumArtBytes { get; set; }
    public double TimingOffsetSeconds { get; set; }
    public Func<double>? SongPositionProvider { get; set; }

    public OverlayRenderState Clone() => (OverlayRenderState)MemberwiseClone();
}

/// <summary>
/// Hosts the OverlayWindow, DirectCompHost, GlyphAtlas, and plugin-driven frame loop.
/// When paused/inactive, draws one transparent frame and sleeps for near-zero CPU.
/// </summary>
public sealed class OverlayRenderer : IDisposable
{
    private readonly OverlayWindow _window;
    private readonly StyleRegistry _registry;
    private readonly IAudioAnalyzer? _audioAnalyzer;
    private readonly LyricObjectMatcher _objectMatcher = LyricObjectMatcher.LoadOrCreateDefault();
    private readonly LyricObjectsRenderer _objectsRenderer = new();
    private readonly AsciiElementVisualizerRenderer _asciiVisualizer = new();
    private readonly AlbumArtRenderer _albumArtRenderer = new();
    private readonly Lock _stateLock = new();
    private readonly ManualResetEventSlim _wakeSignal = new(true);

    private LyricDocument? _lastRawLyrics;
    private LyricDocument _annotatedLyrics = LyricDocument.Empty;

    private OverlayRenderState _state = new();
    private DirectCompHost? _host;
    private FisheyePostProcess? _fisheye;
    private GlyphAtlas? _glyphAtlas;
    private BundledFonts? _bundledFonts;
    private float _fisheyeSpringPos;
    private float _fisheyeSpringVel;
    private readonly SyncTelemetry _sync = new();
    private readonly SongClockInterpolator _songClock = new();
    private readonly List<double> _frameTimesMs = new(600);
    private readonly Lock _metricsLock = new();
    private int _lastSyncWordKey = int.MinValue;
    private double _lastDesktopCheckTime = -10.0;
    private bool _isDesktopVisible = true;
    private float _lyricVisibility = 1f;
    private Vortice.Direct2D1.ID2D1GradientStopCollection? _focusDimStops;
    private Vortice.Direct2D1.ID2D1RadialGradientBrush? _focusDimBrush;
    private float _focusDimAlpha;
    private int _lastTrackGeneration = -1;
    private Thread? _renderThread;
    private volatile bool _stopRequested;
    private volatile bool _resizePending;
    private int _pendingWidth;
    private int _pendingHeight;
    private float _pendingDpiScale = 1f;
    private bool _disposed;

    public StyleRegistry Registry => _registry;
    public SyncTelemetry Sync => _sync;

    public (int Frames, double AvgMs, double P95Ms, double MaxMs, int Over25Ms, double Fps) GetFrameStats()
    {
        double[] copy;
        lock (_metricsLock)
        {
            if (_frameTimesMs.Count == 0)
                return (0, 0, 0, 0, 0, 0);
            copy = _frameTimesMs.ToArray();
        }
        Array.Sort(copy);
        double avg = copy.Average();
        double p95 = copy[Math.Min(copy.Length - 1, (int)(copy.Length * 0.95))];
        double max = copy[^1];
        int over25 = copy.Count(ms => ms > 25.0);
        double fps = avg > 0 ? 1000.0 / avg : 0;
        return (copy.Length, avg, p95, max, over25, fps);
    }

    public OverlayRenderer(
        OverlayWindow window,
        StyleRegistry? registry = null,
        IAudioAnalyzer? audioAnalyzer = null)
    {
        _window = window;
        _registry = registry ?? CreateDefaultRegistry();
        _audioAnalyzer = audioAnalyzer;

        _window.BoundsOrDpiChanged += OnBoundsOrDpiChanged;
    }

    public static StyleRegistry CreateDefaultRegistry()
    {
        var registry = new StyleRegistry();
        registry.Register(new FlowLightStyle());
        registry.Register(new AsciiEdgeLightStyle());
        registry.Register(new PulseLightStyle());
        registry.Register(new RippleLightStyle());
        registry.Register(new StillLightStyle());
        registry.Register(new BigLineLyricStyle());
        registry.Register(new AsciiRainLyricStyle());
        registry.Register(new AsciiTypeLyricStyle());
        registry.Register(new BubblesLyricStyle());
        registry.Register(new DropLyricStyle());
        registry.Register(new FisheyeLyricStyle());

        ID2DLyricStyle[] textEffects =
        [
            new SplitFlapLyricStyle(),
            new TypewriterLyricStyle(),
            new ScrambleDecodeLyricStyle(),
            new MaskRiseLyricStyle(),
            new GradientFlowLyricStyle(),
            new WordStaggerLyricStyle(),
            new VariableWeightLyricStyle(),
            new MarkerHighlightLyricStyle(),
            new NumberCountUpLyricStyle(),
            new RotatingWordLyricStyle(),
            new ScrollRevealLyricStyle(),
            new OutlineToFillLyricStyle(),
            new RgbGlitchLyricStyle(),
            new TextOnPathLyricStyle(),
            new SquiggleUnderlineLyricStyle(),
            new Extrude3DLyricStyle(),
            new TextMaskLyricStyle(),
            new StrikeReplaceLyricStyle()
        ];

        registry.Register(new AutoMixLyricStyle(textEffects));
        foreach (var fx in textEffects)
            registry.Register(fx);

        return registry;
    }

    public void UpdateState(Action<OverlayRenderState> mutate)
    {
        lock (_stateLock)
        {
            mutate(_state);
        }
        _wakeSignal.Set();
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_renderThread is not null)
            return;

        _window.Start();
        _stopRequested = false;

        _renderThread = new Thread(RenderLoop)
        {
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
            Name = "MDim.OverlayRenderer"
        };
        _renderThread.Start();
    }

    private void OnBoundsOrDpiChanged(object? sender, MonitorDescriptor monitor)
    {
        Volatile.Write(ref _pendingWidth, monitor.Width);
        Volatile.Write(ref _pendingHeight, monitor.Height);
        Volatile.Write(ref _pendingDpiScale, monitor.DpiScale);
        _resizePending = true;
        _wakeSignal.Set();
    }

    private void RenderLoop()
    {
        var mon = _window.CurrentMonitor;
        _host = new DirectCompHost(_window.Handle, mon.Width, mon.Height, mon.DpiScale);
        _fisheye = new FisheyePostProcess(_host);
        _bundledFonts = new BundledFonts(_host.DWrite);
        _glyphAtlas = new GlyphAtlas(_host.Context, _host.DWrite, _bundledFonts, fontSize: 18f);

        var sw = Stopwatch.StartNew();
        double lastElapsed = sw.Elapsed.TotalSeconds;
        bool wasClearedForIdle = false;

        while (!_stopRequested)
        {
            if (_resizePending)
            {
                _resizePending = false;
                float nextDpi = Volatile.Read(ref _pendingDpiScale);
                bool dpiChanged = Math.Abs(nextDpi - _host.DpiScale) > 0.05f;
                _host.Resize(
                    Volatile.Read(ref _pendingWidth),
                    Volatile.Read(ref _pendingHeight),
                    nextDpi);

                if (dpiChanged)
                {
                    _glyphAtlas?.Dispose();
                    _glyphAtlas = new GlyphAtlas(_host.Context, _host.DWrite, _bundledFonts, fontSize: 18f);
                }
                wasClearedForIdle = false;
            }

            OverlayRenderState snap;
            lock (_stateLock)
            {
                snap = _state.Clone();
            }

            bool shouldDraw = snap.IsActive && (snap.ShowGlow || snap.ShowLyrics);
            if (!shouldDraw)
            {
                if (!wasClearedForIdle)
                {
                    _host.ClearAndPresentTransparent();
                    wasClearedForIdle = true;
                }

                _wakeSignal.Reset();
                if (!_stopRequested)
                    _wakeSignal.Wait(TimeSpan.FromSeconds(1));
                lastElapsed = sw.Elapsed.TotalSeconds;
                continue;
            }

            wasClearedForIdle = false;

            double now = sw.Elapsed.TotalSeconds;
            float dt = (float)Math.Clamp(now - lastElapsed, 0.0, 0.1);
            lastElapsed = now;

            // Check desktop visibility at ~4 Hz so lyrics only appear on the desktop (never over apps).
            // In Night Mode, lyrics always stay visible over the pure black backdrop.
            if (snap.NightModeActive)
            {
                _isDesktopVisible = true;
                _lyricVisibility = 1f;
            }
            else if (snap.LyricsOnDesktopOnly)
            {
                if (now - _lastDesktopCheckTime >= 0.25)
                {
                    _lastDesktopCheckTime = now;
                    _isDesktopVisible = DesktopVisibilityDetector.IsDesktopVisible(_window.CurrentMonitor, _window.Handle);
                }
                float targetVis = _isDesktopVisible ? 1f : 0f;
                float step = dt / 0.18f; // Smooth 180 ms fade between desktop and apps
                _lyricVisibility = _lyricVisibility < targetVis
                    ? Math.Min(targetVis, _lyricVisibility + step)
                    : Math.Max(targetVis, _lyricVisibility - step);
            }
            else
            {
                _isDesktopVisible = true;
                _lyricVisibility = 1f;
            }

            var audio = _audioAnalyzer is not null
                ? _audioAnalyzer.ReadFrame(now)
                : AudioFrame.Silent;

            // Annotate lyric object cues ONCE when the lyrics document changes — never per frame.
            if (!ReferenceEquals(snap.Lyrics, _lastRawLyrics))
            {
                _lastRawLyrics = snap.Lyrics;
                _annotatedLyrics = _objectMatcher.Annotate(snap.Lyrics);
            }

            // Reset song clock immediately on track change so old track position never leaks in.
            if (snap.TrackGeneration != _lastTrackGeneration)
            {
                _lastTrackGeneration = snap.TrackGeneration;
                _songClock.Reset();
            }

            double rawSongPos = (snap.SongPositionProvider?.Invoke() ?? 0.0) + snap.TimingOffsetSeconds;
            double songPos = _songClock.Sample(rawSongPos, snap.IsActive);
            var lines = _annotatedLyrics.Lines;
            int lineIdx = lines.Count > 0 ? LyricsTimeline.LineAt(lines, songPos) : -1;
            var currentLine = lineIdx >= 0 && lineIdx < lines.Count ? lines[lineIdx] : null;
            var (wordIdx, wordProg) = LyricsTimeline.ActiveWordProgress(currentLine, songPos);

            if (currentLine?.Words is { Count: > 0 } wList && wordIdx >= 0)
            {
                int syncKey = (lineIdx << 12) ^ wordIdx;
                if (syncKey != _lastSyncWordKey)
                {
                    _lastSyncWordKey = syncKey;
                    _sync.Record(wList[wordIdx].Time, songPos);
                }
            }

            float logicalW = _host.Width / _host.DpiScale;
            float logicalH = _host.Height / _host.DpiScale;
            var curMon = _window.CurrentMonitor;

            // Detect whether we have genuinely timestamped lyrics or should fall back cleanly to Album Art
            bool hasRealSyncedLyrics = _annotatedLyrics.Lines.Count > 0 &&
                                       (_annotatedLyrics.Kind is LyricsKind.Words or LyricsKind.Lines);
            bool showAlbumArtFallback = snap.ShowLyrics &&
                                        snap.AlbumArtFallbackWhenUnsynced &&
                                        snap.HasActiveTrack &&
                                        !hasRealSyncedLyrics &&
                                        _lyricVisibility > 0.005f;

            // Detect long instrumental gaps so Focus Dim smoothly lifts when no lyrics are being sung.
            bool hasActiveSungLine = showAlbumArtFallback || (currentLine is not null && !string.IsNullOrWhiteSpace(currentLine.Text));
            if (!showAlbumArtFallback && hasActiveSungLine && currentLine!.EndTime.HasValue && songPos > currentLine.EndTime.Value + 1.8)
                hasActiveSungLine = false;

            float targetDim = (!snap.NightModeActive && snap.IsActive && snap.ShowLyrics && snap.FocusDimEnabled && hasActiveSungLine && _lyricVisibility > 0.01f)
                ? Math.Clamp(snap.FocusDimIntensity, 0f, 0.85f) * _lyricVisibility
                : 0f;
            float dimStep = dt / 0.60f; // Smooth 600 ms fade in/out
            _focusDimAlpha = _focusDimAlpha < targetDim
                ? Math.Min(targetDim, _focusDimAlpha + dimStep)
                : Math.Max(targetDim, _focusDimAlpha - dimStep);

            // Night Mode: ~1.8x thicker & brighter edge glow with wider bloom (own slider) + slow shift for burn-in safety.
            float nightMult = snap.NightModeActive ? Math.Clamp(snap.NightModeGlowScale, 0.6f, 2.5f) : 1.0f;
            float effectiveThickness = snap.Thickness * nightMult;
            float effectiveBrightness = snap.NightModeActive
                ? Math.Clamp(snap.Brightness * nightMult, 0.45f, 2.4f)
                : snap.Brightness;
            float shiftX = snap.NightModeActive ? MathF.Sin((float)(now * 0.055)) * 22f : 0f;
            float shiftY = snap.NightModeActive ? MathF.Cos((float)(now * 0.042)) * 14f : 0f;

            var frame = new StyleFrameContext(
                ViewportWidth: logicalW,
                ViewportHeight: logicalH,
                DpiScale: _host.DpiScale,
                ElapsedSeconds: now,
                DeltaSeconds: dt,
                Color0: snap.Color0,
                Color1: snap.Color1,
                Color2: snap.Color2,
                Thickness: effectiveThickness,
                Brightness: effectiveBrightness,
                Speed: snap.Speed,
                BassLevel: audio.BassLevel,
                BeatTriggered: audio.BeatTriggered,
                ShowGlow: snap.ShowGlow,
                ShowLyrics: snap.ShowLyrics,
                IsPlaying: snap.IsActive,
                CurrentLineText: currentLine?.Text ?? string.Empty,
                WordIndex: wordIdx,
                WordProgress: wordProg,
                SpectrumBands: audio.Bands,
                Lines: lines,
                CurrentLineIndex: lineIdx,
                CurrentLine: currentLine,
                SongPositionSeconds: songPos,
                ShowObjects: snap.ShowObjects,
                ObjectIntensity: snap.NightModeActive ? snap.ObjectIntensity * 0.72f : snap.ObjectIntensity,
                WorkAreaCenterX: curMon.WorkCenterXDip + shiftX,
                WorkAreaCenterY: curMon.WorkCenterYDip + shiftY,
                LyricVerticalPosition: snap.LyricVerticalPosition,
                LyricSizeScale: snap.LyricSizeScale,
                MotionIntensity: snap.MotionIntensity,
                SongTempoFactor: TextMotionHelper.EstimateTempoFactor(currentLine),
                LyricOpacity: _lyricVisibility,
                VisualTheme: snap.VisualTheme,
                NightModeActive: snap.NightModeActive,
                MidLevel: audio.MidLevel,
                HighLevel: audio.HighLevel,
                AsciiElementPlacement: snap.AsciiElementPlacement,
                AsciiElementShape: snap.AsciiElementShape,
                AsciiElementIntensity: snap.AsciiElementIntensity,
                AsciiElementSizeScale: snap.AsciiElementSizeScale,
                TrackGeneration: snap.TrackGeneration);

            var frameSw = Stopwatch.StartNew();

            // Bass-hit damped spring pulse briefly raises fisheye distortion then eases back.
            float baseFish = snap.FisheyeEnabled ? Math.Clamp(snap.FisheyeStrength, 0f, 1.0f) : 0f;
            if (baseFish > 0.005f)
            {
                if (audio.BeatTriggered)
                    _fisheyeSpringVel += 2.2f;
                float accel = -120f * _fisheyeSpringPos - 16f * _fisheyeSpringVel;
                _fisheyeSpringVel += accel * dt;
                _fisheyeSpringPos = Math.Clamp(_fisheyeSpringPos + _fisheyeSpringVel * dt, 0f, 0.42f);
            }
            else
            {
                _fisheyeSpringPos = 0f;
                _fisheyeSpringVel = 0f;
            }
            float effectiveFisheye = baseFish > 0.005f
                ? Math.Clamp(baseFish + _fisheyeSpringPos * Math.Max(0.35f, baseFish), 0f, 1.0f)
                : 0f;

            _host.Context.Target = _host.TargetBitmap;
            _host.BeginDraw();
            var ctx = new D2DRenderContext(_host.Context, _host.DWrite, _glyphAtlas, _bundledFonts, frame);

            var activeLight = snap.ShowGlow ? _registry.GetLight(snap.LightStyleId) as ID2DLightStyle : null;
            bool isHeroVisualizer = snap.ShowLyrics &&
                                    _lyricVisibility > 0.005f &&
                                    snap.AsciiElementPlacement == AsciiElementPlacement.VisualizerOnly;
            bool isFallbackVisualizer = snap.ShowLyrics &&
                                        _lyricVisibility > 0.005f &&
                                        !hasRealSyncedLyrics &&
                                        snap.HasActiveTrack &&
                                        snap.AsciiElementPlacement == AsciiElementPlacement.NoLyricsFallback;
            bool isBehindVisualizer = snap.ShowLyrics &&
                                      _lyricVisibility > 0.005f &&
                                      snap.AsciiElementPlacement == AsciiElementPlacement.BehindLyrics;

            bool drawLyricsNow = snap.ShowLyrics && _lyricVisibility > 0.005f && !showAlbumArtFallback && !isHeroVisualizer && !isFallbackVisualizer;
            var activeLyric = drawLyricsNow ? _registry.GetLyric(snap.LyricStyleId) as ID2DLyricStyle : null;
            float lyricCenterY = frame.WorkAreaCenterY + frame.LyricVerticalPosition * (logicalH * 0.34f);

            // Focus Dim vignette sits behind lyrics / album art & objects.
            if (_focusDimAlpha > 0.005f)
            {
                DrawFocusDim(_host.Context, logicalW, logicalH, frame.WorkAreaCenterX, lyricCenterY, _focusDimAlpha);
            }

            // Edge glow renders directly to the swapchain backbuffer so it is NEVER distorted.
            activeLight?.Render(in ctx);

            if (isHeroVisualizer || isFallbackVisualizer)
            {
                _albumArtRenderer.Render(in ctx, snap.AlbumArtBytes, snap.TrackTitle, snap.TrackArtist, false);
                _asciiVisualizer.Render(in ctx, heroMode: true);
                _host.EndDrawAndPresent(syncInterval: 1);
            }
            else if (showAlbumArtFallback)
            {
                if (isBehindVisualizer)
                    _asciiVisualizer.Render(in ctx, heroMode: false);
                _albumArtRenderer.Render(in ctx, snap.AlbumArtBytes, snap.TrackTitle, snap.TrackArtist, snap.IsActive);
                _host.EndDrawAndPresent(syncInterval: 1);
            }
            else if (effectiveFisheye > 0.005f && activeLyric is not null &&
                     _fisheye is not null && _fisheye.EnsureTargets() && _fisheye.LayerBitmap is not null)
            {
                _albumArtRenderer.Render(in ctx, snap.AlbumArtBytes, snap.TrackTitle, snap.TrackArtist, false);
                if (isBehindVisualizer)
                    _asciiVisualizer.Render(in ctx, heroMode: false);
                _host.EndDrawOnly();

                _host.Context.Target = _fisheye!.LayerBitmap;
                _host.Context.BeginDraw();
                _host.Context.Clear(new Vortice.Mathematics.Color4(0f, 0f, 0f, 0f));

                if (snap.ShowObjects)
                    _objectsRenderer.Render(in ctx, activeLyric!.PreferredObjectMode, effectiveFisheye);
                activeLyric!.Render(in ctx);

                _host.Context.EndDraw();
                _host.Context.Target = _host.TargetBitmap;

                float cu = frame.WorkAreaCenterX / Math.Max(1f, logicalW);
                float cv = lyricCenterY / Math.Max(1f, logicalH);
                _fisheye.CompositeOntoBackBuffer(cu, cv, effectiveFisheye);
                _host.Present(syncInterval: 1);
            }
            else
            {
                _albumArtRenderer.Render(in ctx, snap.AlbumArtBytes, snap.TrackTitle, snap.TrackArtist, false);
                if (isBehindVisualizer)
                    _asciiVisualizer.Render(in ctx, heroMode: false);
                if (snap.ShowObjects && activeLyric is not null)
                    _objectsRenderer.Render(in ctx, activeLyric.PreferredObjectMode, 0f);
                activeLyric?.Render(in ctx);

                _host.EndDrawAndPresent(syncInterval: 1);
            }
            frameSw.Stop();

            lock (_metricsLock)
            {
                if (_frameTimesMs.Count >= 600)
                    _frameTimesMs.RemoveAt(0);
                _frameTimesMs.Add(frameSw.Elapsed.TotalMilliseconds);
            }

            bool anyAnimated = (activeLight?.IsAnimated ?? false) || (activeLyric?.IsAnimated ?? false);
            if (!anyAnimated)
            {
                _wakeSignal.Reset();
                _wakeSignal.Wait(TimeSpan.FromMilliseconds(250));
            }
        }

        _focusDimBrush?.Dispose();
        _focusDimBrush = null;
        _focusDimStops?.Dispose();
        _focusDimStops = null;
        _albumArtRenderer.Dispose();
        _fisheye?.Dispose();
        _fisheye = null;
        _glyphAtlas?.Dispose();
        _glyphAtlas = null;
        _bundledFonts?.Dispose();
        _bundledFonts = null;
        foreach (var l in _registry.LightStyles)
            if (l is IDisposable dl) dl.Dispose();
        foreach (var ly in _registry.LyricStyles)
            if (ly is IDisposable dly) dly.Dispose();
        _host.Dispose();
        _host = null;
    }

    private void DrawFocusDim(
        Vortice.Direct2D1.ID2D1DeviceContext canvas,
        float w,
        float h,
        float cx,
        float cy,
        float alpha)
    {
        float rx = Math.Max(w * 0.62f, 380f);
        float ry = Math.Max(h * 0.44f, 240f);
        if (_focusDimBrush is null)
        {
            Vortice.Direct2D1.GradientStop[] stops =
            [
                new(0.00f, new Vortice.Mathematics.Color4(0f, 0f, 0f, 0.90f)),
                new(0.45f, new Vortice.Mathematics.Color4(0f, 0f, 0f, 0.68f)),
                new(1.00f, new Vortice.Mathematics.Color4(0f, 0f, 0f, 0.28f))
            ];
            _focusDimStops = canvas.CreateGradientStopCollection(stops, Vortice.Direct2D1.Gamma.Linear, Vortice.Direct2D1.ExtendMode.Clamp);
            _focusDimBrush = canvas.CreateRadialGradientBrush(
                new Vortice.Direct2D1.RadialGradientBrushProperties(new System.Numerics.Vector2(cx, cy), System.Numerics.Vector2.Zero, rx, ry),
                _focusDimStops);
        }
        _focusDimBrush.Center = new System.Numerics.Vector2(cx, cy);
        _focusDimBrush.RadiusX = rx;
        _focusDimBrush.RadiusY = ry;
        _focusDimBrush.Opacity = Math.Clamp(alpha, 0f, 0.92f);
        canvas.FillRectangle(new Vortice.Mathematics.Rect(0f, 0f, w, h), _focusDimBrush);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _window.BoundsOrDpiChanged -= OnBoundsOrDpiChanged;
        _stopRequested = true;
        _wakeSignal.Set();
        _renderThread?.Join(TimeSpan.FromSeconds(2));
        _asciiVisualizer.Dispose();
        _wakeSignal.Dispose();
    }
}
