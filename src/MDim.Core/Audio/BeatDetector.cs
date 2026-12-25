namespace MDim.Core.Audio;

/// <summary>
/// Self-levelling bass meter and adaptive beat onset detector.
/// Quiet and loud tracks both animate cleanly without per-track tuning.
/// </summary>
public sealed class BeatDetector
{
    private readonly double _cooldownSeconds;
    private readonly float _sensitivity;

    private float _floor = 0.002f;
    private float _peak = 0.04f;
    private float _smoothedBass;
    private float _avgBass;
    private float _prevBass;
    private double _lastBeatSeconds = -10.0;

    public float SmoothedBass => _smoothedBass;

    public BeatDetector(double cooldownSeconds = 0.21, float sensitivity = 1.24f)
    {
        _cooldownSeconds = cooldownSeconds;
        _sensitivity = sensitivity;
    }

    public void Reset()
    {
        _floor = 0.002f;
        _peak = 0.04f;
        _smoothedBass = 0f;
        _avgBass = 0f;
        _prevBass = 0f;
        _lastBeatSeconds = -10.0;
    }

    public (float BassLevel, bool BeatTriggered) Update(float rawBass, double nowSeconds)
    {
        rawBass = Math.Max(0f, rawBass);

        // Adaptive noise floor / peak tracking (works cleanly at low AND high Windows volumes).
        _floor = Math.Min(_floor * 0.992f + rawBass * 0.008f, rawBass + 0.001f);
        _peak = Math.Max(_peak * 0.994f, rawBass);
        float span = Math.Max(0.015f, _peak - _floor);

        float normalized = Math.Clamp((rawBass - _floor) / span, 0f, 1f);
        float attackRelease = normalized > _smoothedBass ? 0.62f : 0.14f;
        _smoothedBass += (normalized - _smoothedBass) * attackRelease;

        // Beat onset: sharp rising edge above moving average, gated by cooldown.
        // Low minimum guards let quiet/normal-volume tracks (30-60% Windows volume) catch every kick.
        float risingFlux = rawBass - _prevBass;
        bool energyHigh = rawBass > Math.Max(0.0045f, _avgBass * _sensitivity);
        bool risingEdge = risingFlux > Math.Max(0.0018f, _avgBass * 0.16f);
        bool cooledDown = (nowSeconds - _lastBeatSeconds) >= _cooldownSeconds;

        bool beat = energyHigh && risingEdge && cooledDown;
        if (beat)
            _lastBeatSeconds = nowSeconds;

        _avgBass += (rawBass - _avgBass) * 0.09f;
        _prevBass = rawBass;

        return (_smoothedBass, beat);
    }
}
