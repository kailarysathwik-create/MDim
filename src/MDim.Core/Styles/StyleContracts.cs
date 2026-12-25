using MDim.Core.Lyrics;
using MDim.Core.Palette;

namespace MDim.Core.Styles;

public enum LyricObjectRenderMode
{
    NeonLines,
    Ascii
}

public enum MotionIntensity
{
    Off,
    Calm,
    Lively
}

public enum VisualTheme
{
    Neon,
    Cel
}

public enum AsciiElementShape
{
    TrebleClef,
    EighthNote,
    BeamedNotes,
    AutoCycle
}

public enum AsciiElementPlacement
{
    Off,
    BehindLyrics,
    VisualizerOnly,
    NoLyricsFallback
}

public interface IStylePlugin
{
    string Id { get; }
    string DisplayName { get; }
    string Description { get; }
    bool IsAnimated => true;
}

public interface ILightStyle : IStylePlugin
{
    LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;
}

public interface ILyricStyle : IStylePlugin
{
    LyricObjectRenderMode PreferredObjectMode => LyricObjectRenderMode.NeonLines;
}

/// <summary>
/// Per-frame state passed to every light and lyric style plugin.
/// </summary>
public readonly record struct StyleFrameContext(
    float ViewportWidth,
    float ViewportHeight,
    float DpiScale,
    double ElapsedSeconds,
    float DeltaSeconds,
    RgbColor Color0,
    RgbColor Color1,
    RgbColor Color2,
    float Thickness,
    float Brightness,
    float Speed,
    float BassLevel,
    bool BeatTriggered,
    bool ShowGlow,
    bool ShowLyrics,
    bool IsPlaying,
    string CurrentLineText = "",
    int WordIndex = -1,
    float WordProgress = 0f,
    float[]? SpectrumBands = null,
    IReadOnlyList<LyricLine>? Lines = null,
    int CurrentLineIndex = -1,
    LyricLine? CurrentLine = null,
    double SongPositionSeconds = 0.0,
    bool ShowObjects = true,
    float ObjectIntensity = 0.7f,
    float WorkAreaCenterX = 0f,
    float WorkAreaCenterY = 0f,
    float LyricVerticalPosition = 0f,
    float LyricSizeScale = 1f,
    MotionIntensity MotionIntensity = MotionIntensity.Calm,
    float SongTempoFactor = 1f,
    float LyricOpacity = 1f,
    VisualTheme VisualTheme = VisualTheme.Cel,
    bool NightModeActive = false,
    float MidLevel = 0f,
    float HighLevel = 0f,
    AsciiElementPlacement AsciiElementPlacement = AsciiElementPlacement.Off,
    AsciiElementShape AsciiElementShape = AsciiElementShape.TrebleClef,
    float AsciiElementIntensity = 0.72f,
    float AsciiElementSizeScale = 1.0f,
    int TrackGeneration = 0);

/// <summary>
/// Registry for light and lyric style plugins so the renderer never switches on style names.
/// </summary>
public sealed class StyleRegistry
{
    private readonly List<ILightStyle> _lightStyles = [];
    private readonly List<ILyricStyle> _lyricStyles = [];
    private readonly Dictionary<string, ILightStyle> _lightById = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ILyricStyle> _lyricById = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ILightStyle> LightStyles => _lightStyles;
    public IReadOnlyList<ILyricStyle> LyricStyles => _lyricStyles;

    public void Register(ILightStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (string.IsNullOrWhiteSpace(style.Id))
            throw new ArgumentException("Style Id cannot be empty.", nameof(style));

        if (_lightById.TryGetValue(style.Id, out var existing))
        {
            int idx = _lightStyles.IndexOf(existing);
            if (idx >= 0) _lightStyles[idx] = style;
        }
        else
        {
            _lightStyles.Add(style);
        }

        _lightById[style.Id] = style;
    }

    public void Register(ILyricStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (string.IsNullOrWhiteSpace(style.Id))
            throw new ArgumentException("Style Id cannot be empty.", nameof(style));

        if (_lyricById.TryGetValue(style.Id, out var existing))
        {
            int idx = _lyricStyles.IndexOf(existing);
            if (idx >= 0) _lyricStyles[idx] = style;
        }
        else
        {
            _lyricStyles.Add(style);
        }

        _lyricById[style.Id] = style;
    }

    public ILightStyle? GetLight(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id) && _lightById.TryGetValue(id, out var found))
            return found;

        return _lightStyles.Count > 0 ? _lightStyles[0] : null;
    }

    public ILyricStyle? GetLyric(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id) && _lyricById.TryGetValue(id, out var found))
            return found;

        return _lyricStyles.Count > 0 ? _lyricStyles[0] : null;
    }
}
