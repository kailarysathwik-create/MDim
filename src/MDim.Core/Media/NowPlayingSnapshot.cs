namespace MDim.Core.Media;

public enum PlaybackState
{
    Unknown,
    Closed,
    Opened,
    Changing,
    Stopped,
    Playing,
    Paused
}

public sealed record NowPlayingSnapshot(
    string SourceAppId,
    string Title,
    string Artist,
    string Album,
    TimeSpan Duration,
    TimeSpan Position,
    DateTimeOffset PositionUpdatedAt,
    PlaybackState State,
    byte[]? ThumbnailBytes = null,
    string? ThumbnailContentType = null)
{
    public bool IsPlaying => State == PlaybackState.Playing;

    public bool HasTrack =>
        !string.IsNullOrWhiteSpace(Title) || !string.IsNullOrWhiteSpace(Artist);

    public string TrackKey => PlaybackClock.BuildTrackKey(Title, Artist, Album);

    public TimeSpan GetExtrapolatedPosition(DateTimeOffset now) =>
        PlaybackClock.Extrapolate(Position, PositionUpdatedAt, now, Duration, IsPlaying);

    public string FormatSummary() =>
        HasTrack
            ? (string.IsNullOrWhiteSpace(Artist) ? Title : $"{Artist} - {Title}")
            : "(nothing playing)";
}
