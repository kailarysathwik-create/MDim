using MDim.Core.Styles;

namespace MDim.Core.Config;

public sealed class AppSettings
{
    public const int CurrentConfigVersion = 3;
    public int ConfigVersion { get; set; } = CurrentConfigVersion;

    public bool ShowGlow { get; set; } = true;
    public bool ShowLyrics { get; set; } = true;
    public bool AlbumArtFallbackWhenUnsynced { get; set; } = true;
    public bool LyricsOnDesktopOnly { get; set; } = true;
    public bool FocusDimEnabled { get; set; } = true;
    public float FocusDimIntensity { get; set; } = 0.40f;
    public bool FisheyeEnabled { get; set; } = true;
    public float FisheyeStrength { get; set; } = 0.35f;
    public int SyncOffsetMs { get; set; } = -250;
    public bool ShowObjects { get; set; } = true;
    public float ObjectIntensity { get; set; } = 0.7f;

    public AsciiElementPlacement AsciiElementPlacement { get; set; } = AsciiElementPlacement.BehindLyrics;
    public AsciiElementShape AsciiElementShape { get; set; } = AsciiElementShape.TrebleClef;
    public float AsciiElementIntensity { get; set; } = 0.72f;
    public float AsciiElementSizeScale { get; set; } = 1.0f;

    public string LightStyleId { get; set; } = "flow";
    public string LyricStyleId { get; set; } = "big-line";

    public int MonitorIndex { get; set; } = 0;
    public string? MonitorDeviceName { get; set; }

    public float Thickness { get; set; } = 32f;
    public float Brightness { get; set; } = 0.95f;
    public float Speed { get; set; } = 1.0f;
    public float NightModeGlowScale { get; set; } = 1.80f;

    public bool UseAlbumColors { get; set; } = true;
    public string ManualColor0 { get; set; } = "#ff2e5b";
    public string ManualColor1 { get; set; } = "#8f3dff";
    public string ManualColor2 { get; set; } = "#ff6a2b";

    public float LyricVerticalPosition { get; set; } = -0.16f;
    public float LyricSizeScale { get; set; } = 1.18f;
    public MotionIntensity MotionIntensity { get; set; } = MotionIntensity.Calm;
    public VisualTheme VisualTheme { get; set; } = VisualTheme.Cel;

    public bool StartWithWindows { get; set; } = false;
    public bool HasSeenTour { get; set; } = false;
}
