using System.Diagnostics;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Styles.Light;
using MDim.Overlay.Windowing;

namespace MDim.Overlay.Rendering;

public sealed class OverlayRenderState
{
    public bool IsActive { get; set; } = true;
    public bool ShowGlow { get; set; } = true;
    public bool ShowLyrics { get; set; } = false;
    public string LightStyleId { get; set; } = "still";
    public string LyricStyleId { get; set; } = "big-line";
    public float Thickness { get; set; } = 32f;
    public float Brightness { get; set; } = 0.9f;
    public float Speed { get; set; } = 1.0f;
    public RgbColor Color0 { get; set; } = new(255, 46, 91);   // MDim crimson
    public RgbColor Color1 { get; set; } = new(143, 61, 255);  // Violet accent
    public RgbColor Color2 { get; set; } = new(255, 106, 43);  // Warm ember

    public OverlayRenderState Clone() => (OverlayRenderState)MemberwiseClone();
}

/// <summary>
/// Hosts the OverlayWindow, DirectCompHost, and plugin-driven frame loop.
/// When paused/inactive, draws one transparent frame and sleeps for near-zero CPU.
/// </summary>
public sealed class OverlayRenderer : IDisposable
{
    private readonly OverlayWindow _window;
    private readonly StyleRegistry _registry;
    private readonly Lock _stateLock = new();
    private readonly ManualResetEventSlim _wakeSignal = new(true);

    private OverlayRenderState _state = new();
    private DirectCompHost? _host;
    private Thread? _renderThread;
    private volatile bool _stopRequested;
    private volatile bool _resizePending;
    private int _pendingWidth;
    private int _pendingHeight;
    private float _pendingDpiScale = 1f;
    private bool _disposed;

    public StyleRegistry Registry => _registry;

    public OverlayRenderer(OverlayWindow window, StyleRegistry? registry = null)
    {
        _window = window;
        _registry = registry ?? CreateDefaultRegistry();

        _window.BoundsOrDpiChanged += OnBoundsOrDpiChanged;
    }

    public static StyleRegistry CreateDefaultRegistry()
    {
        var registry = new StyleRegistry();
        registry.Register(new StillLightStyle());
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

        var sw = Stopwatch.StartNew();
        double lastElapsed = sw.Elapsed.TotalSeconds;
        bool wasClearedForIdle = false;

        while (!_stopRequested)
        {
            if (_resizePending)
            {
                _resizePending = false;
                _host.Resize(
                    Volatile.Read(ref _pendingWidth),
                    Volatile.Read(ref _pendingHeight),
                    Volatile.Read(ref _pendingDpiScale));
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

            float logicalW = _host.Width / _host.DpiScale;
            float logicalH = _host.Height / _host.DpiScale;

            var frame = new StyleFrameContext(
                ViewportWidth: logicalW,
                ViewportHeight: logicalH,
                DpiScale: _host.DpiScale,
                ElapsedSeconds: now,
                DeltaSeconds: dt,
                Color0: snap.Color0,
                Color1: snap.Color1,
                Color2: snap.Color2,
                Thickness: snap.Thickness,
                Brightness: snap.Brightness,
                Speed: snap.Speed,
                BassLevel: 0f,
                BeatTriggered: false,
                ShowGlow: snap.ShowGlow,
                ShowLyrics: snap.ShowLyrics,
                IsPlaying: snap.IsActive);

            _host.BeginDraw();
            var ctx = new D2DRenderContext(_host.Context, _host.DWrite, frame);

            var activeLight = snap.ShowGlow ? _registry.GetLight(snap.LightStyleId) as ID2DLightStyle : null;
            var activeLyric = snap.ShowLyrics ? _registry.GetLyric(snap.LyricStyleId) as ID2DLyricStyle : null;

            activeLight?.Render(in ctx);
            activeLyric?.Render(in ctx);

            _host.EndDrawAndPresent(syncInterval: 1);

            bool anyAnimated = (activeLight?.IsAnimated ?? false) || (activeLyric?.IsAnimated ?? false);
            if (!anyAnimated)
            {
                _wakeSignal.Reset();
                _wakeSignal.Wait(TimeSpan.FromMilliseconds(250));
            }
        }

        _host.Dispose();
        _host = null;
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
        _wakeSignal.Dispose();
    }
}
