using System.Diagnostics;

namespace MDim.Core.Media;

/// <summary>
/// High-resolution per-frame song position interpolator.
/// Smoothly advances position every frame between coarse player updates,
/// snaps on seeks (> 0.35s jump), and freezes instantaneously when paused.
/// </summary>
public sealed class SongClockInterpolator
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _anchorSongPos;
    private double _anchorWallSec;
    private double _lastReportedPos = double.NaN;
    private bool _initialized;

    public void Reset()
    {
        _initialized = false;
        _lastReportedPos = double.NaN;
    }

    public double Sample(double reportedSongSeconds, bool isPlaying)
    {
        double wallNow = _clock.Elapsed.TotalSeconds;

        if (!_initialized)
        {
            _initialized = true;
            _anchorSongPos = reportedSongSeconds;
            _anchorWallSec = wallNow;
            _lastReportedPos = reportedSongSeconds;
            return reportedSongSeconds;
        }

        if (!isPlaying)
        {
            _anchorSongPos = reportedSongSeconds;
            _anchorWallSec = wallNow;
            _lastReportedPos = reportedSongSeconds;
            return reportedSongSeconds;
        }

        double interpolated = _anchorSongPos + (wallNow - _anchorWallSec);
        bool sourceChanged = double.IsNaN(_lastReportedPos) || Math.Abs(reportedSongSeconds - _lastReportedPos) > 0.005;

        if (sourceChanged)
        {
            double error = reportedSongSeconds - interpolated;
            if (Math.Abs(error) > 0.35)
            {
                // Real seek or track jump: snap instantly.
                _anchorSongPos = reportedSongSeconds;
                _anchorWallSec = wallNow;
                interpolated = reportedSongSeconds;
            }
            else
            {
                // Gentle phase lock toward player update without visible stutter.
                _anchorSongPos = interpolated + error * 0.25;
                _anchorWallSec = wallNow;
                interpolated = _anchorSongPos;
            }
            _lastReportedPos = reportedSongSeconds;
        }

        return Math.Max(0.0, interpolated);
    }
}
