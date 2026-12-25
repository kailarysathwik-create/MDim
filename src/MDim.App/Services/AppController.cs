using System.Diagnostics;
using MDim.Core.Audio;
using MDim.Core.Config;
using MDim.Core.Lyrics;
using MDim.Core.Media;
using MDim.Core.Objects;
using MDim.Core.Palette;
using MDim.Core.Preview;
using MDim.Core.Styles;
using MDim.Overlay.Rendering;
using MDim.Overlay.Windowing;

namespace MDim.App.Services;

public sealed record StatusSnapshot(
    string PlayerName,
    string TrackLine,
    string LyricsStatus,
    double OffsetSeconds,
    bool IsPlaying,
    bool IsPreview,
    RgbColor Color0,
    RgbColor Color1,
    RgbColor Color2);

/// <summary>
/// Central orchestrator owning the overlay, audio loopback, GSMTC media listener,
/// LRCLIB fetcher, persistence stores, global hotkeys, and preview demo track.
/// </summary>
public sealed class AppController : IDisposable
{
    private readonly SettingsStore _settingsStore = new();
    private readonly SongOffsetStore _offsetStore = new();
    private readonly LrclibClient _lrclib = new();
    private readonly WasapiLoopbackAnalyzer _audio = new();
    private readonly GsmtcNowPlayingSource _media = new();
    private readonly GlobalHotkeyService _hotkeys = new();
    private readonly OverlayWindow _window;
    private readonly OverlayRenderer _renderer;
    private readonly CancellationTokenSource _cts = new();

    private readonly LyricDocument _demoLyrics = DemoTrackProvider.CreateDemoLyrics();
    private readonly Stopwatch _demoClock = Stopwatch.StartNew();
    private readonly Lock _saveLock = new();
    private Timer? _saveDebounceTimer;
    private bool _settingsDirty;

    private string? _lastTrackKey;
    private int _trackGeneration;
    private (RgbColor C0, RgbColor C1, RgbColor C2) _albumColors = PalettePresets.DefaultTriplet;
    private LyricDocument _currentLyrics = LyricDocument.Empty;
    private NowPlayingSnapshot? _currentTrack;
    private bool _isPreviewMode;
    private bool _isNightMode;
    private bool _disposed;

    public AppSettings Settings { get; }
    public IReadOnlyList<ILightStyle> LightStyles => _renderer.Registry.LightStyles;
    public IReadOnlyList<ILyricStyle> LyricStyles => _renderer.Registry.LyricStyles;
    public bool IsPreviewMode => _isPreviewMode;
    public bool IsNightMode => _isNightMode;

    public event EventHandler<StatusSnapshot>? StatusChanged;
    public event EventHandler? SettingsChanged;
    public event EventHandler<bool>? NightModeRequested;

    public AppController()
    {
        Settings = _settingsStore.Load();
        Settings.StartWithWindows = StartupRegistration.IsEnabled();

        var monitor = MonitorHelper.ResolveMonitor(Settings.MonitorIndex, Settings.MonitorDeviceName);
        Settings.MonitorIndex = monitor.Index;
        Settings.MonitorDeviceName = monitor.DeviceName;

        _window = new OverlayWindow(monitor);
        _renderer = new OverlayRenderer(_window, audioAnalyzer: _audio);

        _hotkeys.HotkeyPressed += OnHotkeyPressed;
        _media.TrackChanged += OnTrackChanged;
    }

    public async Task StartAsync()
    {
        _audio.Start();
        ApplyStateToRenderer();

        _renderer.UpdateState(s =>
        {
            s.SongPositionProvider = () => _isPreviewMode
                ? _demoClock.Elapsed.TotalSeconds % DemoTrackProvider.DurationSeconds
                : _currentTrack?.GetExtrapolatedPosition(DateTimeOffset.UtcNow).TotalSeconds ?? 0.0;
        });

        _renderer.Start();

        await _media.StartAsync(_cts.Token);
        await HandleTrackSnapshotAsync(_media.Current);
        RaiseStatus();
    }

    public void UpdateSettings(Action<AppSettings> mutate, bool notifyViewModel = true, bool updateStatus = true)
    {
        mutate(Settings);
        ScheduleSave();
        ApplyStateToRenderer();
        if (notifyViewModel)
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        if (updateStatus)
            RaiseStatus();
    }

    private void ScheduleSave()
    {
        lock (_saveLock)
        {
            _settingsDirty = true;
            _saveDebounceTimer ??= new Timer(_ => FlushSettingsSave(), null, 300, Timeout.Infinite);
            _saveDebounceTimer.Change(300, Timeout.Infinite);
        }
    }

    private void FlushSettingsSave()
    {
        bool shouldSave;
        lock (_saveLock)
        {
            shouldSave = _settingsDirty;
            _settingsDirty = false;
        }

        if (shouldSave)
        {
            try { _settingsStore.Save(Settings); }
            catch { }
        }
    }

    public void SelectMonitor(int index, string? deviceName = null)
    {
        var mon = MonitorHelper.ResolveMonitor(index, deviceName);
        Settings.MonitorIndex = mon.Index;
        Settings.MonitorDeviceName = mon.DeviceName;
        _settingsStore.Save(Settings);
        _window.MoveToMonitor(mon.Index);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
        RaiseStatus();
    }

    public void SetPreviewMode(bool enabled)
    {
        _isPreviewMode = enabled;
        if (enabled)
            _demoClock.Restart();

        ApplyStateToRenderer();
        SettingsChanged?.Invoke(this, EventArgs.Empty);
        RaiseStatus();
    }

    public void RequestToggleNightMode() => NightModeRequested?.Invoke(this, !_isNightMode);

    public void SetNightModeActive(bool active)
    {
        _isNightMode = active;
        ApplyStateToRenderer();
        RaiseStatus();
    }

    public void EnsureOverlayOnTop() => _window.EnsureTopMost();

    public void AdjustOffset(double deltaSeconds)
    {
        string key = ActiveTrackKey();
        if (string.IsNullOrWhiteSpace(key))
            return;

        _offsetStore.Adjust(key, deltaSeconds);
        ApplyStateToRenderer();
        RaiseStatus();
    }

    public void ResetOffset()
    {
        string key = ActiveTrackKey();
        if (string.IsNullOrWhiteSpace(key))
            return;

        _offsetStore.Reset(key);
        ApplyStateToRenderer();
        RaiseStatus();
    }

    public void OpenObjectsJson()
    {
        string path = LyricObjectMatcher.UserObjectsJsonPath;
        LyricObjectMatcher.LoadOrCreateDefault(path);
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch { }
    }

    private string ActiveTrackKey() =>
        _isPreviewMode ? "mdim|demo" : (_currentTrack?.TrackKey ?? string.Empty);

    private void OnHotkeyPressed(object? sender, HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.ToggleNightMode:
                RequestToggleNightMode();
                break;
            case HotkeyAction.ToggleFocusDim:
                UpdateSettings(s => s.FocusDimEnabled = !s.FocusDimEnabled);
                break;
            case HotkeyAction.ToggleFisheye:
                UpdateSettings(s => s.FisheyeEnabled = !s.FisheyeEnabled);
                break;
            case HotkeyAction.ToggleLyrics:
                UpdateSettings(s => s.ShowLyrics = !s.ShowLyrics);
                break;
            case HotkeyAction.ToggleGlow:
                UpdateSettings(s => s.ShowGlow = !s.ShowGlow);
                break;
            case HotkeyAction.OffsetEarlier:
                AdjustOffset(-0.10);
                break;
            case HotkeyAction.OffsetLater:
                AdjustOffset(+0.10);
                break;
        }
    }

    private void OnTrackChanged(object? sender, NowPlayingSnapshot? snapshot)
    {
        if (_disposed || _cts.IsCancellationRequested)
            return;

        _ = Task.Run(async () =>
        {
            try { await HandleTrackSnapshotAsync(snapshot); }
            catch (OperationCanceledException) { }
        });
    }

    private async Task HandleTrackSnapshotAsync(NowPlayingSnapshot? snap)
    {
        _currentTrack = snap;
        string key = snap?.TrackKey ?? string.Empty;

        if (snap is not null && snap.HasTrack && !string.Equals(key, _lastTrackKey, StringComparison.Ordinal))
        {
            _lastTrackKey = key;
            _trackGeneration++;
            _currentLyrics = LyricDocument.Empty;
            ApplyStateToRenderer();
            RaiseStatus();

            var colorTask = ThumbnailColorReader.ExtractTripletAsync(snap.ThumbnailBytes, _cts.Token);
            var lyricsTask = _lrclib.FetchLyricsAsync(snap, _cts.Token);
            await Task.WhenAll(colorTask, lyricsTask);

            if (string.Equals(_lastTrackKey, key, StringComparison.Ordinal))
            {
                _albumColors = colorTask.Result;
                _currentLyrics = lyricsTask.Result;
            }
        }
        else if (snap is null || !snap.HasTrack)
        {
            _lastTrackKey = null;
            _currentLyrics = LyricDocument.Empty;
        }

        ApplyStateToRenderer();
        RaiseStatus();
    }

    private void ApplyStateToRenderer()
    {
        var (c0, c1, c2) = ResolveActivePalette();
        bool active = _isPreviewMode || (_currentTrack?.IsPlaying ?? false);
        double offset = (_isPreviewMode ? 0.0 : Settings.SyncOffsetMs / 1000.0) + _offsetStore.Get(ActiveTrackKey());
        var lyrics = _isPreviewMode ? _demoLyrics : _currentLyrics;

        _renderer.UpdateState(s =>
        {
            s.IsActive = active;
            s.ShowGlow = Settings.ShowGlow;
            s.ShowLyrics = Settings.ShowLyrics;
            s.AlbumArtFallbackWhenUnsynced = Settings.AlbumArtFallbackWhenUnsynced;
            s.LyricsOnDesktopOnly = Settings.LyricsOnDesktopOnly;
            s.FocusDimEnabled = Settings.FocusDimEnabled;
            s.FocusDimIntensity = Settings.FocusDimIntensity;
            s.FisheyeEnabled = Settings.FisheyeEnabled;
            s.FisheyeStrength = Settings.FisheyeStrength;
            s.NightModeActive = _isNightMode;
            s.TrackGeneration = _trackGeneration;
            s.ShowObjects = Settings.ShowObjects;
            s.ObjectIntensity = Settings.ObjectIntensity;
            s.AsciiElementPlacement = Settings.AsciiElementPlacement;
            s.AsciiElementShape = Settings.AsciiElementShape;
            s.AsciiElementIntensity = Settings.AsciiElementIntensity;
            s.AsciiElementSizeScale = Settings.AsciiElementSizeScale;
            s.LightStyleId = Settings.LightStyleId;
            s.LyricStyleId = Settings.LyricStyleId;
            s.Thickness = Settings.Thickness;
            s.Brightness = Settings.Brightness;
            s.Speed = Settings.Speed;
            s.NightModeGlowScale = Settings.NightModeGlowScale;
            s.LyricVerticalPosition = Settings.LyricVerticalPosition;
            s.LyricSizeScale = Settings.LyricSizeScale;
            s.MotionIntensity = Settings.MotionIntensity;
            s.VisualTheme = Settings.VisualTheme;
            s.Color0 = c0;
            s.Color1 = c1;
            s.Color2 = c2;
            s.TimingOffsetSeconds = offset;
            s.Lyrics = lyrics;
            s.HasActiveTrack = _isPreviewMode || (_currentTrack?.HasTrack ?? false);
            s.TrackTitle = _isPreviewMode ? DemoTrackProvider.Title : (_currentTrack?.Title ?? string.Empty);
            s.TrackArtist = _isPreviewMode ? DemoTrackProvider.Artist : (_currentTrack?.Artist ?? string.Empty);
            s.AlbumArtBytes = _isPreviewMode ? null : _currentTrack?.ThumbnailBytes;
        });
    }

    private (RgbColor C0, RgbColor C1, RgbColor C2) ResolveActivePalette()
    {
        if (_isPreviewMode && Settings.UseAlbumColors)
            return DemoTrackProvider.Palette;

        if (Settings.UseAlbumColors)
            return _albumColors;

        RgbColor.TryParseHex(Settings.ManualColor0, out var c0);
        RgbColor.TryParseHex(Settings.ManualColor1, out var c1);
        RgbColor.TryParseHex(Settings.ManualColor2, out var c2);
        return (c0, c1, c2);
    }

    private void RaiseStatus()
    {
        var (c0, c1, c2) = ResolveActivePalette();
        double offset = _offsetStore.Get(ActiveTrackKey());

        if (_isPreviewMode)
        {
            StatusChanged?.Invoke(this, new StatusSnapshot(
                "Preview",
                $"{DemoTrackProvider.Artist} - {DemoTrackProvider.Title}",
                $"Demo ({_demoLyrics.Lines.Count} lines)",
                offset,
                true,
                true,
                c0, c1, c2));
            return;
        }

        string player = _currentTrack?.FriendlyPlayerName ?? "Idle";
        string track = _currentTrack?.FormatSummary() ?? "(nothing playing)";
        string lyr = _currentLyrics.Lines.Count > 0
            ? (_currentLyrics.Kind == LyricsKind.Estimated
                ? (Settings.AlbumArtFallbackWhenUnsynced
                    ? "Unsynced only — showing album art"
                    : $"Unsynced/estimated ({_currentLyrics.Lines.Count} lines)")
                : $"{_currentLyrics.Kind} ({_currentLyrics.Lines.Count} lines)")
            : (_currentTrack?.HasTrack == true
                ? (Settings.AlbumArtFallbackWhenUnsynced ? "No lyrics — showing album art" : "No lyrics found")
                : "Waiting for music");

        StatusChanged?.Invoke(this, new StatusSnapshot(
            player,
            track,
            lyr,
            offset,
            _currentTrack?.IsPlaying ?? false,
            false,
            c0, c1, c2));
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _cts.Cancel();
        lock (_saveLock)
        {
            _saveDebounceTimer?.Dispose();
            _saveDebounceTimer = null;
        }
        FlushSettingsSave();
        _hotkeys.HotkeyPressed -= OnHotkeyPressed;
        _media.TrackChanged -= OnTrackChanged;
        _hotkeys.Dispose();
        _media.Dispose();
        _audio.Stop();
        _audio.Dispose();
        _renderer.Dispose();
        _window.Dispose();
        _lrclib.Dispose();
        _cts.Dispose();
    }
}
