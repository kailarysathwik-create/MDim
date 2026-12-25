using MDim.Core.Media;
using Xunit;

namespace MDim.Core.Tests;

public sealed class PlaybackClockTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Extrapolate_AddsElapsedTimeWhenPlaying()
    {
        var result = PlaybackClock.Extrapolate(
            basePosition: TimeSpan.FromSeconds(10),
            lastUpdated: T0,
            now: T0.AddSeconds(4.5),
            duration: TimeSpan.FromMinutes(3),
            isPlaying: true);

        Assert.Equal(TimeSpan.FromSeconds(14.5), result);
    }

    [Fact]
    public void Extrapolate_ContinuesPastThirtySecondsWithoutFreezing()
    {
        var result = PlaybackClock.Extrapolate(
            basePosition: TimeSpan.FromSeconds(10),
            lastUpdated: T0,
            now: T0.AddSeconds(95),
            duration: TimeSpan.FromMinutes(3),
            isPlaying: true);

        Assert.Equal(TimeSpan.FromSeconds(105), result);
    }

    [Fact]
    public void Extrapolate_DoesNotAdvanceWhenPaused()
    {
        var result = PlaybackClock.Extrapolate(
            basePosition: TimeSpan.FromSeconds(42),
            lastUpdated: T0,
            now: T0.AddSeconds(20),
            duration: TimeSpan.FromMinutes(3),
            isPlaying: false);

        Assert.Equal(TimeSpan.FromSeconds(42), result);
    }

    [Fact]
    public void Extrapolate_ClampsToDurationAndZero()
    {
        var over = PlaybackClock.Extrapolate(
            basePosition: TimeSpan.FromSeconds(170),
            lastUpdated: T0,
            now: T0.AddSeconds(30),
            duration: TimeSpan.FromSeconds(180),
            isPlaying: true);

        var negative = PlaybackClock.Extrapolate(
            basePosition: TimeSpan.FromSeconds(-5),
            lastUpdated: T0,
            now: T0.AddSeconds(-2),
            duration: TimeSpan.FromSeconds(180),
            isPlaying: true);

        Assert.Equal(TimeSpan.FromSeconds(180), over);
        Assert.Equal(TimeSpan.Zero, negative);
    }

    [Fact]
    public void Extrapolate_IgnoresDefaultTimestampAndFutureSkew()
    {
        var missing = PlaybackClock.Extrapolate(
            TimeSpan.FromSeconds(12),
            DateTimeOffset.MinValue,
            T0,
            TimeSpan.FromMinutes(3),
            isPlaying: true);

        var future = PlaybackClock.Extrapolate(
            TimeSpan.FromSeconds(12),
            T0.AddSeconds(5),
            T0,
            TimeSpan.FromMinutes(3),
            isPlaying: true);

        Assert.Equal(TimeSpan.FromSeconds(12), missing);
        Assert.Equal(TimeSpan.FromSeconds(12), future);
    }

    [Fact]
    public void SelectPreferredSession_PrefersPlayingThenCurrentThenFirst()
    {
        var a = new FakeSession("A", false);
        var b = new FakeSession("B", true);
        var c = new FakeSession("C", false);

        Assert.Same(b, PlaybackClock.SelectPreferredSession([a, b, c], a, s => s.Playing));
        Assert.Same(c, PlaybackClock.SelectPreferredSession([a, c], c, s => s.Playing));
        Assert.Same(a, PlaybackClock.SelectPreferredSession([a, c], null, s => s.Playing));
        Assert.Null(PlaybackClock.SelectPreferredSession(Array.Empty<FakeSession>(), null, s => s.Playing));
    }

    [Fact]
    public void BuildTrackKey_NormalizesWhitespaceAndCase()
    {
        Assert.Equal(
            "the band|night sky|echoes",
            PlaybackClock.BuildTrackKey("  Night   Sky ", "The  Band", "ECHOES"));
    }

    [Fact]
    public void FormatTime_FormatsMinutesAndHours()
    {
        Assert.Equal("0:00", PlaybackClock.FormatTime(TimeSpan.FromSeconds(-2)));
        Assert.Equal("1:02", PlaybackClock.FormatTime(TimeSpan.FromSeconds(62.5)));
        Assert.Equal("1:05:09", PlaybackClock.FormatTime(new TimeSpan(1, 5, 9)));
    }

    private sealed record FakeSession(string Name, bool Playing);
}
