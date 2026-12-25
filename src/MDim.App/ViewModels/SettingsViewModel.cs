using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MDim.App.Services;
using MDim.Core.Palette;
using MDim.Core.Styles;
using MDim.Overlay.Windowing;

namespace MDim.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppController _controller;
    private bool _syncing;

    public IReadOnlyList<ILightStyle> LightStyles => _controller.LightStyles;
    public IReadOnlyList<ILyricStyle> LyricStyles => _controller.LyricStyles;
    public ObservableCollection<MonitorDescriptor> Monitors { get; } = [];
    public IReadOnlyList<MotionIntensity> MotionOptions { get; } = [MotionIntensity.Off, MotionIntensity.Calm, MotionIntensity.Lively];
    public IReadOnlyList<VisualTheme> ThemeOptions { get; } = [VisualTheme.Cel, VisualTheme.Neon];
    public IReadOnlyList<string> PresetNames { get; } = PalettePresets.All.Keys.Where(k => !k.StartsWith("From ", StringComparison.OrdinalIgnoreCase)).ToList();

    [ObservableProperty] private bool _showGlow;
    [ObservableProperty] private bool _showLyrics;
    [ObservableProperty] private bool _albumArtFallbackWhenUnsynced;
    [ObservableProperty] private bool _lyricsOnDesktopOnly;
    [ObservableProperty] private bool _focusDimEnabled;
    [ObservableProperty] private float _focusDimIntensity;
    [ObservableProperty] private bool _fisheyeEnabled;
    [ObservableProperty] private float _fisheyeStrength;
    [ObservableProperty] private int _syncOffsetMs;
    [ObservableProperty] private bool _showObjects;
    [ObservableProperty] private float _objectIntensity;
    [ObservableProperty] private string _selectedLightStyleId = "flow";
    [ObservableProperty] private string _selectedLyricStyleId = "big-line";
    [ObservableProperty] private MonitorDescriptor? _selectedMonitor;
    [ObservableProperty] private float _thickness;
    [ObservableProperty] private float _brightness;
    [ObservableProperty] private float _speed;
    [ObservableProperty] private float _nightModeGlowScale;
    [ObservableProperty] private bool _useAlbumColors;
    [ObservableProperty] private string _manualColor0 = "#ff2e5b";
    [ObservableProperty] private string _manualColor1 = "#8f3dff";
    [ObservableProperty] private string _manualColor2 = "#ff6a2b";
    [ObservableProperty] private float _lyricVerticalPosition;
    [ObservableProperty] private float _lyricSizeScale;
    [ObservableProperty] private MotionIntensity _motionIntensity;
    [ObservableProperty] private VisualTheme _visualTheme;
    [ObservableProperty] private bool _previewMode;
    [ObservableProperty] private bool _startWithWindows;

    [ObservableProperty] private string _playerBadge = "Idle";
    [ObservableProperty] private string _trackTitle = "Waiting for music...";
    [ObservableProperty] private string _lyricsStatus = "No track active";
    [ObservableProperty] private string _offsetLabel = "0 ms";
    [ObservableProperty] private string _appVersionLabel = $"v{UpdateChecker.GetCurrentVersionString()}";
    [ObservableProperty] private string _updateStatusText = "Check for updates";
    [ObservableProperty] private string _updateUrl = UpdateChecker.ReleasesPage;
    [ObservableProperty] private bool _isUpdateAvailable;
    [ObservableProperty] private bool _isTourOpen;
    [ObservableProperty] private int _tourStepIndex;
    [ObservableProperty] private string _tourStepBadge = "1 / 4";
    [ObservableProperty] private string _tourTitle = string.Empty;
    [ObservableProperty] private string _tourBody = string.Empty;
    [ObservableProperty] private string _tourNextLabel = "Next";
    [ObservableProperty] private bool _tourCanGoBack;
    [ObservableProperty] private Brush _swatch0 = Brushes.DeepPink;
    [ObservableProperty] private Brush _swatch1 = Brushes.BlueViolet;
    [ObservableProperty] private Brush _swatch2 = Brushes.OrangeRed;

    public SettingsViewModel(AppController controller)
    {
        _controller = controller;
        RefreshMonitors();
        SyncFromController();

        _controller.SettingsChanged += (_, _) => Application.Current.Dispatcher.InvokeAsync(SyncFromController);
        _controller.StatusChanged += (_, snap) => Application.Current.Dispatcher.InvokeAsync(() => ApplyStatus(snap));
        _ = CheckUpdatesSilentlyAsync();

        if (!_controller.Settings.HasSeenTour)
        {
            TourStepIndex = 0;
            ApplyTourStep();
            IsTourOpen = true;
        }
    }

    private async Task CheckUpdatesSilentlyAsync()
    {
        var result = await UpdateChecker.CheckAsync();
        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            IsUpdateAvailable = result.IsUpdateAvailable;
            UpdateUrl = result.ReleaseUrl;
            UpdateStatusText = result.IsUpdateAvailable ? $"Update v{result.LatestVersion}" : (result.IsStoreManaged ? "Store auto-update" : "Check updates");
        });
    }

    public void RefreshMonitors()
    {
        Monitors.Clear();
        foreach (var m in MonitorHelper.GetMonitors())
            Monitors.Add(m);
    }

    private void SyncFromController()
    {
        _syncing = true;
        try
        {
            var s = _controller.Settings;
            ShowGlow = s.ShowGlow;
            ShowLyrics = s.ShowLyrics;
            AlbumArtFallbackWhenUnsynced = s.AlbumArtFallbackWhenUnsynced;
            LyricsOnDesktopOnly = s.LyricsOnDesktopOnly;
            FocusDimEnabled = s.FocusDimEnabled;
            FocusDimIntensity = s.FocusDimIntensity;
            FisheyeEnabled = s.FisheyeEnabled;
            FisheyeStrength = s.FisheyeStrength;
            SyncOffsetMs = s.SyncOffsetMs;
            ShowObjects = s.ShowObjects;
            ObjectIntensity = s.ObjectIntensity;
            SelectedLightStyleId = s.LightStyleId;
            SelectedLyricStyleId = s.LyricStyleId;
            SelectedMonitor = Monitors.FirstOrDefault(m => m.Index == s.MonitorIndex) ?? Monitors.FirstOrDefault();
            Thickness = s.Thickness;
            Brightness = s.Brightness;
            Speed = s.Speed;
            NightModeGlowScale = s.NightModeGlowScale;
            UseAlbumColors = s.UseAlbumColors;
            ManualColor0 = s.ManualColor0;
            ManualColor1 = s.ManualColor1;
            ManualColor2 = s.ManualColor2;
            LyricVerticalPosition = s.LyricVerticalPosition;
            LyricSizeScale = s.LyricSizeScale;
            MotionIntensity = s.MotionIntensity;
            VisualTheme = s.VisualTheme;
            PreviewMode = _controller.IsPreviewMode;
            StartWithWindows = s.StartWithWindows;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void ApplyStatus(StatusSnapshot snap)
    {
        PlayerBadge = snap.PlayerName;
        TrackTitle = snap.TrackLine;
        LyricsStatus = snap.LyricsStatus;
        OffsetLabel = $"{snap.OffsetSeconds * 1000:+0;-0;0} ms";
        Swatch0 = ToBrush(snap.Color0);
        Swatch1 = ToBrush(snap.Color1);
        Swatch2 = ToBrush(snap.Color2);
    }

    partial void OnShowGlowChanged(bool value) { if (!_syncing) _controller.UpdateSettings(s => s.ShowGlow = value); }
    partial void OnShowLyricsChanged(bool value) { if (!_syncing) _controller.UpdateSettings(s => s.ShowLyrics = value); }
    partial void OnAlbumArtFallbackWhenUnsyncedChanged(bool value) { if (!_syncing) _controller.UpdateSettings(s => s.AlbumArtFallbackWhenUnsynced = value); }
    partial void OnLyricsOnDesktopOnlyChanged(bool value) { if (!_syncing) _controller.UpdateSettings(s => s.LyricsOnDesktopOnly = value); }
    partial void OnFocusDimEnabledChanged(bool value) { if (!_syncing) _controller.UpdateSettings(s => s.FocusDimEnabled = value); }
    partial void OnFocusDimIntensityChanged(float value) { if (!_syncing) _controller.UpdateSettings(s => s.FocusDimIntensity = value); }
    partial void OnFisheyeEnabledChanged(bool value) { if (!_syncing) _controller.UpdateSettings(s => s.FisheyeEnabled = value); }
    partial void OnFisheyeStrengthChanged(float value) { if (!_syncing) _controller.UpdateSettings(s => s.FisheyeStrength = value); }
    partial void OnSyncOffsetMsChanged(int value) { if (!_syncing) _controller.UpdateSettings(s => s.SyncOffsetMs = value); }
    partial void OnShowObjectsChanged(bool value) { if (!_syncing) _controller.UpdateSettings(s => s.ShowObjects = value); }
    partial void OnObjectIntensityChanged(float value) { if (!_syncing) _controller.UpdateSettings(s => s.ObjectIntensity = value); }
    partial void OnSelectedLightStyleIdChanged(string value) { if (!_syncing && !string.IsNullOrEmpty(value)) _controller.UpdateSettings(s => s.LightStyleId = value); }
    partial void OnSelectedLyricStyleIdChanged(string value) { if (!_syncing && !string.IsNullOrEmpty(value)) _controller.UpdateSettings(s => s.LyricStyleId = value); }
    partial void OnSelectedMonitorChanged(MonitorDescriptor? value) { if (!_syncing && value is not null) _controller.SelectMonitor(value.Index, value.DeviceName); }
    partial void OnThicknessChanged(float value) { if (!_syncing) _controller.UpdateSettings(s => s.Thickness = value); }
    partial void OnBrightnessChanged(float value) { if (!_syncing) _controller.UpdateSettings(s => s.Brightness = value); }
    partial void OnSpeedChanged(float value) { if (!_syncing) _controller.UpdateSettings(s => s.Speed = value); }
    partial void OnNightModeGlowScaleChanged(float value) { if (!_syncing) _controller.UpdateSettings(s => s.NightModeGlowScale = value); }
    partial void OnUseAlbumColorsChanged(bool value) { if (!_syncing) _controller.UpdateSettings(s => s.UseAlbumColors = value); }
    partial void OnManualColor0Changed(string value) { if (!_syncing && RgbColor.TryParseHex(value, out _)) _controller.UpdateSettings(s => s.ManualColor0 = value); }
    partial void OnManualColor1Changed(string value) { if (!_syncing && RgbColor.TryParseHex(value, out _)) _controller.UpdateSettings(s => s.ManualColor1 = value); }
    partial void OnManualColor2Changed(string value) { if (!_syncing && RgbColor.TryParseHex(value, out _)) _controller.UpdateSettings(s => s.ManualColor2 = value); }
    partial void OnLyricVerticalPositionChanged(float value) { if (!_syncing) _controller.UpdateSettings(s => s.LyricVerticalPosition = value); }
    partial void OnLyricSizeScaleChanged(float value) { if (!_syncing) _controller.UpdateSettings(s => s.LyricSizeScale = value); }
    partial void OnMotionIntensityChanged(MotionIntensity value) { if (!_syncing) _controller.UpdateSettings(s => s.MotionIntensity = value); }
    partial void OnVisualThemeChanged(VisualTheme value) { if (!_syncing) _controller.UpdateSettings(s => s.VisualTheme = value); }
    partial void OnPreviewModeChanged(bool value) { if (!_syncing) _controller.SetPreviewMode(value); }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (!_syncing)
        {
            _controller.UpdateSettings(s =>
            {
                s.StartWithWindows = value;
                StartupRegistration.SetEnabled(value);
            });
        }
    }

    [RelayCommand] private void OffsetEarlier() => _controller.AdjustOffset(-0.10);
    [RelayCommand] private void OffsetLater() => _controller.AdjustOffset(+0.10);
    [RelayCommand] private void OffsetReset() => _controller.ResetOffset();
    [RelayCommand] private void OpenObjectsJson() => _controller.OpenObjectsJson();
    [RelayCommand] private void EnterNightMode() => _controller.RequestToggleNightMode();

    [RelayCommand]
    private void StartTour()
    {
        TourStepIndex = 0;
        ApplyTourStep();
        IsTourOpen = true;
    }

    [RelayCommand]
    private void NextTourStep()
    {
        if (TourStepIndex >= 3)
        {
            SkipTour();
            return;
        }
        TourStepIndex++;
        ApplyTourStep();
    }

    [RelayCommand]
    private void PrevTourStep()
    {
        if (TourStepIndex <= 0)
            return;
        TourStepIndex--;
        ApplyTourStep();
    }

    [RelayCommand]
    private void SkipTour()
    {
        IsTourOpen = false;
        if (!_controller.Settings.HasSeenTour)
            _controller.UpdateSettings(s => s.HasSeenTour = true);
    }

    private void ApplyTourStep()
    {
        TourStepBadge = $"{TourStepIndex + 1} / 4";
        TourCanGoBack = TourStepIndex > 0;
        TourNextLabel = TourStepIndex >= 3 ? "Finish Tour" : "Next";

        (TourTitle, TourBody) = TourStepIndex switch
        {
            0 => ("Welcome to MDim",
                  "Play music on Spotify, Apple Music, or any Windows player. MDim lights up your screen edges with album colors and shows live synced lyrics — or glowing album art when a track has no synced lyrics."),
            1 => ("Styles & Cel / Neon Theme",
                  "Pick your Light Style (Flow, ASCII Edge, Pulse, Ripple) and Lyric Style (Big Line, ASCII Rain, Fisheye, Bubbles). Switch between crisp 3-tone Cel-shaded and glowing Neon anytime."),
            2 => ("Position, Size & Sync",
                  "Use Text Size and Vertical Position to place lyrics where you like. If lyrics feel slightly early or late, nudge timing by ±100 ms with the Sync Offset buttons or Alt+D+Left/Right."),
            _ => ("Night Mode & System Tray",
                  "Click Night Mode (or press Alt+D+M) for an OLED-safe black ambient screen. Closing this window keeps MDim running quietly in your system tray with automatic update checks.")
        };
    }

    [RelayCommand]
    private async Task CheckOrOpenUpdateAsync()
    {
        if (IsUpdateAvailable)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(UpdateUrl) { UseShellExecute = true }); }
            catch { }
            return;
        }

        UpdateStatusText = "Checking...";
        var res = await UpdateChecker.CheckAsync();
        IsUpdateAvailable = res.IsUpdateAvailable;
        UpdateUrl = res.ReleaseUrl;
        UpdateStatusText = res.IsUpdateAvailable
            ? $"Update v{res.LatestVersion}"
            : (res.IsStoreManaged ? "Store auto-update" : $"Up to date (v{res.CurrentVersion})");
    }

    [RelayCommand]
    private void ApplyPreset(string presetName)
    {
        if (!PalettePresets.All.TryGetValue(presetName, out var cols) || cols.Length < 3)
            return;

        _controller.UpdateSettings(s =>
        {
            s.UseAlbumColors = false;
            s.ManualColor0 = cols[0].ToHex();
            s.ManualColor1 = cols[1].ToHex();
            s.ManualColor2 = cols[2].ToHex();
        });
    }

    private static Brush ToBrush(RgbColor c)
    {
        var b = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        b.Freeze();
        return b;
    }
}
