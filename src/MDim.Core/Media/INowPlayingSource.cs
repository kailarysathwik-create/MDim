namespace MDim.Core.Media;

public interface INowPlayingSource : IDisposable
{
    event EventHandler<NowPlayingSnapshot?>? TrackChanged;

    NowPlayingSnapshot? Current { get; }

    Task StartAsync(CancellationToken cancellationToken = default);

    Task RefreshAsync(CancellationToken cancellationToken = default);
}
