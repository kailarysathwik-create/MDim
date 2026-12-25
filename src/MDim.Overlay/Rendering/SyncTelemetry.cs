namespace MDim.Overlay.Rendering;

/// <summary>
/// Tracks word target timestamp vs rendered song position to verify sync error stays under 50 ms.
/// </summary>
public sealed class SyncTelemetry
{
    private double _maxAbsErrorMs;
    private double _lastErrorMs;
    private int _samples;

    public double MaxAbsErrorMs => _maxAbsErrorMs;
    public double LastErrorMs => _lastErrorMs;
    public int Samples => _samples;

    public void Record(double wordTargetSeconds, double drawSongSeconds)
    {
        double errMs = (drawSongSeconds - wordTargetSeconds) * 1000.0;
        _lastErrorMs = errMs;
        double abs = Math.Abs(errMs);
        if (abs > _maxAbsErrorMs)
            _maxAbsErrorMs = abs;
        _samples++;
    }

    public string FormatSummary() =>
        $"sync samples={_samples} last={_lastErrorMs:+0.0;-0.0;0.0}ms max_abs={_maxAbsErrorMs:0.0}ms ({(_maxAbsErrorMs < 50.0 ? "OK <50ms" : "DRIFT")})";
}
