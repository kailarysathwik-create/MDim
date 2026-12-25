using Windows.Media.Control;
using Windows.Storage.Streams;

namespace MDim.Core.Media;

/// <summary>
/// Reads active media session metadata, playback state, timeline, and cover art
/// directly from Windows GlobalSystemMediaTransportControlsSessionManager.
/// </summary>
public sealed class GsmtcNowPlayingSource : INowPlayingSource
{
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly Lock _sessionsLock = new();
    private readonly List<GlobalSystemMediaTransportControlsSession> _trackedSessions = [];

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private NowPlayingSnapshot? _current;
    private string? _lastThumbnailKey;
    private byte[]? _cachedThumbnailBytes;
    private string? _cachedThumbnailContentType;
    private bool _disposed;

    public event EventHandler<NowPlayingSnapshot?>? TrackChanged;

    public NowPlayingSnapshot? Current => Volatile.Read(ref _current);

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_manager is not null)
        {
            await RefreshAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        _manager = await GlobalSystemMediaTransportControlsSessionManager
            .RequestAsync()
            .AsTask(cancellationToken)
            .ConfigureAwait(false);

        _manager.SessionsChanged += OnSessionsChanged;
        _manager.CurrentSessionChanged += OnCurrentSessionChanged;

        RewireSessions();
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed || _manager is null)
            return;

        if (!await _refreshGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            // Another refresh is running; wait for it so callers see updated state.
            await _refreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            if (_disposed || _manager is null)
                return;

            var sessions = _manager.GetSessions().ToList();
            var currentSession = _manager.GetCurrentSession();
            var picked = PlaybackClock.SelectPreferredSession(
                sessions,
                currentSession,
                static s =>
                {
                    try
                    {
                        bool playing = s.GetPlaybackInfo()?.PlaybackStatus ==
                                       GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                        if (!playing)
                            return false;
                        // Prefer Spotify or Apple Music when multiple sessions claim Playing.
                        string id = s.SourceAppUserModelId ?? string.Empty;
                        return id.Contains("Spotify", StringComparison.OrdinalIgnoreCase) ||
                               id.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase) ||
                               id.Contains("iTunes", StringComparison.OrdinalIgnoreCase);
                    }
                    catch
                    {
                        return false;
                    }
                }) ?? PlaybackClock.SelectPreferredSession(
                sessions,
                currentSession,
                static s =>
                {
                    try
                    {
                        return s.GetPlaybackInfo()?.PlaybackStatus ==
                               GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    }
                    catch
                    {
                        return false;
                    }
                });

            if (picked is null)
            {
                Publish(null);
                return;
            }

            GlobalSystemMediaTransportControlsSessionMediaProperties? props = null;
            try
            {
                props = await picked
                    .TryGetMediaPropertiesAsync()
                    .AsTask(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Some players briefly fail media property queries during track transitions.
            }

            var playback = picked.GetPlaybackInfo();
            var timeline = picked.GetTimelineProperties();

            string sourceAppId = picked.SourceAppUserModelId ?? string.Empty;
            string title = props?.Title ?? string.Empty;
            string artist = props?.Artist ?? string.Empty;
            string album = props?.AlbumTitle ?? string.Empty;

            var duration = timeline.EndTime > timeline.StartTime
                ? timeline.EndTime - timeline.StartTime
                : TimeSpan.Zero;
            var position = timeline.Position >= timeline.StartTime
                ? timeline.Position - timeline.StartTime
                : timeline.Position;

            var state = MapState(playback?.PlaybackStatus);
            var updatedAt = timeline.LastUpdatedTime == default
                ? DateTimeOffset.UtcNow
                : timeline.LastUpdatedTime;

            string thumbKey = $"{sourceAppId}|{PlaybackClock.BuildTrackKey(title, artist, album)}";
            byte[]? thumbBytes = _cachedThumbnailBytes;
            string? thumbContentType = _cachedThumbnailContentType;

            if (!string.Equals(thumbKey, _lastThumbnailKey, StringComparison.Ordinal) ||
                (thumbBytes is null && props?.Thumbnail is not null))
            {
                var (bytes, contentType) = await TryReadThumbnailAsync(props?.Thumbnail, cancellationToken)
                    .ConfigureAwait(false);
                _lastThumbnailKey = thumbKey;
                _cachedThumbnailBytes = bytes;
                _cachedThumbnailContentType = contentType;
                thumbBytes = bytes;
                thumbContentType = contentType;
            }

            Publish(new NowPlayingSnapshot(
                sourceAppId,
                title,
                artist,
                album,
                duration,
                position,
                updatedAt,
                state,
                thumbBytes,
                thumbContentType));
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private void Publish(NowPlayingSnapshot? snapshot)
    {
        Volatile.Write(ref _current, snapshot);
        TrackChanged?.Invoke(this, snapshot);
    }

    private void RewireSessions()
    {
        if (_disposed || _manager is null)
            return;

        lock (_sessionsLock)
        {
            foreach (var old in _trackedSessions)
                DetachSession(old);
            _trackedSessions.Clear();

            try
            {
                foreach (var session in _manager.GetSessions())
                {
                    AttachSession(session);
                    _trackedSessions.Add(session);
                }
            }
            catch
            {
                // Ignore transient WinRT errors while sessions are churning.
            }
        }
    }

    private void AttachSession(GlobalSystemMediaTransportControlsSession session)
    {
        session.MediaPropertiesChanged += OnSessionChanged;
        session.PlaybackInfoChanged += OnSessionChanged;
        session.TimelinePropertiesChanged += OnSessionChanged;
    }

    private void DetachSession(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            session.MediaPropertiesChanged -= OnSessionChanged;
            session.PlaybackInfoChanged -= OnSessionChanged;
            session.TimelinePropertiesChanged -= OnSessionChanged;
        }
        catch
        {
            // Session may already be torn down by the OS.
        }
    }

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
    {
        RewireSessions();
        _ = RefreshSafeAsync();
    }

    private void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        _ = RefreshSafeAsync();
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        _ = RefreshSafeAsync();
    }

    private async Task RefreshSafeAsync()
    {
        try
        {
            await RefreshAsync().ConfigureAwait(false);
        }
        catch
        {
            // Background event refresh must not crash the host process.
        }
    }

    private static PlaybackState MapState(GlobalSystemMediaTransportControlsSessionPlaybackStatus? status) =>
        status switch
        {
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed => PlaybackState.Closed,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Opened => PlaybackState.Opened,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing => PlaybackState.Changing,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped => PlaybackState.Stopped,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => PlaybackState.Playing,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => PlaybackState.Paused,
            _ => PlaybackState.Unknown
        };

    private static async Task<(byte[]? Bytes, string? ContentType)> TryReadThumbnailAsync(
        IRandomAccessStreamReference? thumbnail,
        CancellationToken cancellationToken)
    {
        if (thumbnail is null)
            return (null, null);

        try
        {
            using IRandomAccessStreamWithContentType stream = await thumbnail
                .OpenReadAsync()
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            if (stream.Size == 0 || stream.Size > 20 * 1024 * 1024)
                return (null, null);

            uint size = (uint)stream.Size;
            using var reader = new DataReader(stream.GetInputStreamAt(0));
            uint loaded = await reader.LoadAsync(size).AsTask(cancellationToken).ConfigureAwait(false);
            var bytes = new byte[loaded];
            reader.ReadBytes(bytes);

            return (bytes, string.IsNullOrWhiteSpace(stream.ContentType) ? null : stream.ContentType);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return (null, null);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_manager is not null)
        {
            _manager.SessionsChanged -= OnSessionsChanged;
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            _manager = null;
        }

        lock (_sessionsLock)
        {
            foreach (var session in _trackedSessions)
                DetachSession(session);
            _trackedSessions.Clear();
        }

        _refreshGate.Dispose();
    }
}
