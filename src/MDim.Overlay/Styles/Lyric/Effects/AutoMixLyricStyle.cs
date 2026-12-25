using MDim.Core.Styles;
using MDim.Overlay.Rendering;

namespace MDim.Overlay.Styles.Lyric.Effects;

/// <summary>
/// Auto mix: cycles smoothly across all 23 lyric effects, switching strictly at phrase/line breaks
/// (never flickering mid-phrase).
/// </summary>
public sealed class AutoMixLyricStyle : ID2DLyricStyle
{
    private readonly ID2DLyricStyle[] _effects;
    private int _lastLineIndex = int.MinValue;
    private int _activeEffectIndex;

    public string Id => "fx-auto-mix";
    public string DisplayName => "Auto mix (23 effects)";
    public string Description => "Switches between all 23 lyric effects only at phrase breaks.";
    public LyricObjectRenderMode PreferredObjectMode => _effects[_activeEffectIndex].PreferredObjectMode;

    public AutoMixLyricStyle(IEnumerable<ID2DLyricStyle> effects)
    {
        _effects = effects.ToArray();
        if (_effects.Length == 0)
            throw new ArgumentException("AutoMixLyricStyle requires at least one effect.", nameof(effects));
    }

    public void Render(in D2DRenderContext ctx)
    {
        int lineIdx = ctx.Frame.CurrentLineIndex;
        if (lineIdx != _lastLineIndex && lineIdx >= 0)
        {
            _lastLineIndex = lineIdx;
            _activeEffectIndex = Math.Abs(lineIdx) % _effects.Length;
        }
        _effects[_activeEffectIndex].Render(in ctx);
    }
}
