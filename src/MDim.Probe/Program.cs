using System.Globalization;
using System.Text;
using MDim.Core.Media;
using MDim.Overlay.Rendering;
using MDim.Overlay.Windowing;

Console.OutputEncoding = Encoding.UTF8;

if (args.Contains("--overlay", StringComparer.OrdinalIgnoreCase))
{
    RunOverlayDemo(args);
    return;
}

if (args.Contains("--monitors", StringComparer.OrdinalIgnoreCase))
{
    MonitorHelper.EnablePerMonitorV2Dpi();
    foreach (var m in MonitorHelper.GetMonitors())
        Console.WriteLine($"{m.DisplayLabel} | bounds=({m.Left},{m.Top},{m.Width}x{m.Height}) | {m.DeviceName}");
    return;
}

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

static void RunOverlayDemo(string[] args)
{
    MonitorHelper.EnablePerMonitorV2Dpi();
    int monitorIndex = GetIntArg(args, "--monitor", 0);
    float thickness = GetFloatArg(args, "--thickness", 32f);
    float brightness = GetFloatArg(args, "--brightness", 0.9f);
    double seconds = GetFloatArg(args, "--seconds", 0f);

    var monitor = MonitorHelper.ResolveMonitor(monitorIndex);
    Console.WriteLine($"MDim M2 Overlay — {monitor.DisplayLabel} ({monitor.DeviceName})");
    Console.WriteLine($"Thickness={thickness:F0}px  Brightness={brightness:F2}  Click-through=ON");
    Console.WriteLine(seconds > 0 ? $"Auto-closing in {seconds:F1}s..." : "Press Ctrl+C to exit.");

    using var exit = new ManualResetEventSlim(false);
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        exit.Set();
    };

    using var window = new OverlayWindow(monitor);
    using var renderer = new OverlayRenderer(window);
    renderer.UpdateState(s =>
    {
        s.IsActive = true;
        s.ShowGlow = true;
        s.ShowLyrics = false;
        s.LightStyleId = "still";
        s.Thickness = thickness;
        s.Brightness = brightness;
    });
    renderer.Start();

    if (seconds > 0)
        exit.Wait(TimeSpan.FromSeconds(seconds));
    else
        exit.Wait();

    Console.WriteLine("Overlay closed.");
}

static int GetIntArg(string[] args, string name, int fallback)
{
    int idx = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
    return idx >= 0 && idx + 1 < args.Length && int.TryParse(args[idx + 1], out int v) ? v : fallback;
}

static float GetFloatArg(string[] args, string name, float fallback)
{
    int idx = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
    return idx >= 0 && idx + 1 < args.Length &&
           float.TryParse(args[idx + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float v)
        ? v
        : fallback;
}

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
