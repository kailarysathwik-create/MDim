using System.Text;
using MDim.Core.Media;

Console.OutputEncoding = Encoding.UTF8;
Console.Title = "MDim Probe (M1)";

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

bool once = args.Contains("--once", StringComparer.OrdinalIgnoreCase);

using var source = new GsmtcNowPlayingSource();
await source.StartAsync(cts.Token);

if (once)
{
    RenderOnce(source.Current, DateTimeOffset.UtcNow);
    return;
}

Console.WriteLine("MDim M1 Probe — Press Ctrl+C to exit.\n");
using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
int tick = 0;

try
{
    while (true)
    {
        if (tick % 20 == 0)
            await source.RefreshAsync(cts.Token);

        RenderLiveLine(source.Current, DateTimeOffset.UtcNow);
        tick++;

        if (!await timer.WaitForNextTickAsync(cts.Token))
            break;
    }
}
catch (OperationCanceledException)
{
    // Clean Ctrl+C exit.
}

Console.WriteLine("\nStopped.");

static void RenderOnce(NowPlayingSnapshot? snap, DateTimeOffset now)
{
    if (snap is null)
    {
        Console.WriteLine("No active Windows media session detected.");
        return;
    }

    var pos = snap.GetExtrapolatedPosition(now);
    Console.WriteLine($"Player   : {snap.SourceAppId}");
    Console.WriteLine($"State    : {snap.State}");
    Console.WriteLine($"Title    : {snap.Title}");
    Console.WriteLine($"Artist   : {snap.Artist}");
    Console.WriteLine($"Album    : {snap.Album}");
    Console.WriteLine($"Position : {PlaybackClock.FormatTime(pos)} / {PlaybackClock.FormatTime(snap.Duration)} (raw {snap.Position.TotalSeconds:F2}s, updated {(now - snap.PositionUpdatedAt).TotalSeconds:F1}s ago)");
    Console.WriteLine($"Art      : {(snap.ThumbnailBytes is { Length: > 0 } b ? $"{b.Length:N0} bytes ({snap.ThumbnailContentType ?? "unknown"})" : "none")}");
}

static void RenderLiveLine(NowPlayingSnapshot? snap, DateTimeOffset now)
{
    string line;
    if (snap is null || !snap.HasTrack)
    {
        line = "[Idle] No active media session playing.";
    }
    else
    {
        var pos = snap.GetExtrapolatedPosition(now);
        string bar = BuildProgressBar(pos, snap.Duration, 18);
        string art = snap.ThumbnailBytes is { Length: > 0 } b ? $"art:{b.Length / 1024}KB" : "art:none";
        line = $"[{snap.State,-7}] {Truncate(snap.FormatSummary(), 42),-42} {bar} {PlaybackClock.FormatTime(pos)}/{PlaybackClock.FormatTime(snap.Duration)} ({pos.TotalSeconds:F1}s) | {art}";
    }

    int width = Math.Max(40, SafeWindowWidth() - 1);
    if (line.Length > width)
        line = line[..width];
    else
        line = line.PadRight(width);

    Console.Write("\r" + line);
}

static string BuildProgressBar(TimeSpan pos, TimeSpan dur, int width)
{
    if (dur <= TimeSpan.Zero)
        return "[" + new string('-', width) + "]";

    double ratio = Math.Clamp(pos.TotalSeconds / dur.TotalSeconds, 0, 1);
    int filled = (int)Math.Round(ratio * width);
    return "[" + new string('#', filled) + new string('-', width - filled) + "]";
}

static string Truncate(string s, int max) =>
    s.Length <= max ? s : s[..(max - 1)] + "…";

static int SafeWindowWidth()
{
    try
    {
        return Console.WindowWidth;
    }
    catch
    {
        return 120;
    }
}
