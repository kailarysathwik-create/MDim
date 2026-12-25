using System.Diagnostics;
using System.Globalization;
using System.Text;
using MDim.Core.Audio;
using MDim.Core.Lyrics;
using MDim.Core.Media;
using MDim.Core.Palette;
using MDim.Core.Preview;
using MDim.Overlay.Rendering;
using MDim.Overlay.Windowing;

Console.OutputEncoding = Encoding.UTF8;

if (args.Contains("--bench", StringComparer.OrdinalIgnoreCase))
{
    RunBench(args);
    return;
}

if (args.Contains("--preview-shots", StringComparer.OrdinalIgnoreCase))
{
    string outDir = GetStringArg(args, "--preview-shots", Path.Combine(Environment.CurrentDirectory, "preview-shots"));
    var shots = await PreviewShotRenderer.RenderAllAsync(outDir);
    foreach (var (path, label) in shots)
        Console.WriteLine($"SAVED: {path} ({label})");
    return;
}

if (args.Contains("--demo", StringComparer.OrdinalIgnoreCase))
{
    RunDemoOverlay(args);
    return;
}

if (args.Contains("--live", StringComparer.OrdinalIgnoreCase))
{
    await RunLiveOverlayAsync(args);
    return;
}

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

static void RunBench(string[] args)
{
    MonitorHelper.EnablePerMonitorV2Dpi();
    string lightId = GetStringArg(args, "--style", "flow");
    string lyricId = GetStringArg(args, "--lyric-style", "big-line");
    bool fisheyeOn = !string.Equals(GetStringArg(args, "--fisheye", "off"), "off", StringComparison.OrdinalIgnoreCase);
    float fishStrength = GetFloatArg(args, "--fisheye-strength", 0.35f);
    double seconds = GetFloatArg(args, "--seconds", 7f);

    var monitor = MonitorHelper.ResolveMonitor(0);
    var demoLyrics = DemoTrackProvider.CreateDemoLyrics();
    Stopwatch? sw = null;

    Console.WriteLine($"MDim Bench — light={lightId} | lyric={lyricId} | fisheye={(fisheyeOn ? $"{fishStrength:P0}" : "off")} | {seconds:F1}s | {monitor.Width}x{monitor.Height}");

    using var audio = new WasapiLoopbackAnalyzer();
    audio.Start();
    using var window = new OverlayWindow(monitor);
    using var renderer = new OverlayRenderer(window, audioAnalyzer: audio);
    renderer.UpdateState(s =>
    {
        s.IsActive = true;
        s.ShowGlow = true;
        s.ShowLyrics = true;
        s.ShowObjects = true;
        s.LyricsOnDesktopOnly = false;
        s.FisheyeEnabled = fisheyeOn;
        s.FisheyeStrength = fishStrength;
        s.LightStyleId = lightId;
        s.LyricStyleId = lyricId;
        s.Color0 = DemoTrackProvider.Palette.C0;
        s.Color1 = DemoTrackProvider.Palette.C1;
        s.Color2 = DemoTrackProvider.Palette.C2;
        s.Lyrics = demoLyrics;
        s.SongPositionProvider = () =>
        {
            sw ??= Stopwatch.StartNew();
            return sw.Elapsed.TotalSeconds % DemoTrackProvider.DurationSeconds;
        };
    });
    var proc = Process.GetCurrentProcess();
    var cpuStart = proc.TotalProcessorTime;
    var wallSw = Stopwatch.StartNew();
    renderer.Start();
    Console.WriteLine($"PID      : {proc.Id}");
    Thread.Sleep(TimeSpan.FromSeconds(seconds));
    wallSw.Stop();
    var cpuActive = proc.TotalProcessorTime - cpuStart;
    double activeCpuPct = (cpuActive.TotalMilliseconds / (wallSw.Elapsed.TotalMilliseconds * Environment.ProcessorCount)) * 100.0;

    var (frames, avg, p95, max, over25, fps) = renderer.GetFrameStats();

    // Measure paused idle CPU % (draw nothing & sleep)
    renderer.UpdateState(s => s.IsActive = false);
    Thread.Sleep(400);
    var idleStart = proc.TotalProcessorTime;
    var idleWall = Stopwatch.StartNew();
    Thread.Sleep(2500);
    idleWall.Stop();
    double idleCpuPct = ((proc.TotalProcessorTime - idleStart).TotalMilliseconds / (idleWall.Elapsed.TotalMilliseconds * Environment.ProcessorCount)) * 100.0;
    double memMb = proc.WorkingSet64 / (1024.0 * 1024.0);
    audio.Stop();

    Console.WriteLine($"FRAMES   : {frames}");
    Console.WriteLine($"AVG      : {avg:F2} ms ({fps:F1} fps)");
    Console.WriteLine($"P95      : {p95:F2} ms");
    Console.WriteLine($"MAX      : {max:F2} ms");
    Console.WriteLine($">25ms    : {over25} frames");
    Console.WriteLine($"CPU ACT  : {activeCpuPct:F2}% (target < 5%)");
    Console.WriteLine($"CPU IDLE : {idleCpuPct:F2}% (paused)");
    Console.WriteLine($"RAM      : {memMb:F1} MB");
    Console.WriteLine(renderer.Sync.FormatSummary());
}

static void RunDemoOverlay(string[] args)
{
    MonitorHelper.EnablePerMonitorV2Dpi();
    int monitorIndex = GetIntArg(args, "--monitor", 0);
    string lightId = GetStringArg(args, "--style", "flow");
    string lyricId = GetStringArg(args, "--lyric-style", "big-line");
    float thickness = GetFloatArg(args, "--thickness", 30f);
    float brightness = GetFloatArg(args, "--brightness", 0.9f);
    float speed = GetFloatArg(args, "--speed", 1.0f);
    double seconds = GetFloatArg(args, "--seconds", 0f);
    double startAt = GetFloatArg(args, "--start-at", 0f);
    bool overApps = args.Contains("--over-apps", StringComparer.OrdinalIgnoreCase);

    var monitor = MonitorHelper.ResolveMonitor(monitorIndex);
    var demoLyrics = DemoTrackProvider.CreateDemoLyrics();
    Stopwatch? sw = null;

    Console.WriteLine($"MDim Demo — {DemoTrackProvider.Title} | light={lightId} | lyric={lyricId}");
    Console.WriteLine(seconds > 0 ? $"Auto-closing in {seconds:F1}s..." : "Press Ctrl+C to exit.");

    using var exit = new ManualResetEventSlim(false);
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; exit.Set(); };

    using var audio = new WasapiLoopbackAnalyzer();
    audio.Start();

    using var window = new OverlayWindow(monitor);
    using var renderer = new OverlayRenderer(window, audioAnalyzer: audio);
    renderer.UpdateState(s =>
    {
        s.IsActive = true;
        s.ShowGlow = true;
        s.ShowLyrics = true;
        s.LyricsOnDesktopOnly = !overApps;
        s.LightStyleId = lightId;
        s.LyricStyleId = lyricId;
        s.Thickness = thickness;
        s.Brightness = brightness;
        s.Speed = speed;
        s.Color0 = DemoTrackProvider.Palette.C0;
        s.Color1 = DemoTrackProvider.Palette.C1;
        s.Color2 = DemoTrackProvider.Palette.C2;
        s.Lyrics = demoLyrics;
        s.SongPositionProvider = () =>
        {
            sw ??= Stopwatch.StartNew();
            return (startAt + sw.Elapsed.TotalSeconds) % DemoTrackProvider.DurationSeconds;
        };
    });
    renderer.Start();

    if (seconds > 0)
        exit.Wait(TimeSpan.FromSeconds(seconds));
    else
        exit.Wait();

    audio.Stop();
    Console.WriteLine(renderer.Sync.FormatSummary());
    Console.WriteLine("Demo closed.");
}

static async Task RunLiveOverlayAsync(string[] args)
{
    MonitorHelper.EnablePerMonitorV2Dpi();
    int monitorIndex = GetIntArg(args, "--monitor", 0);
    string styleId = GetStringArg(args, "--style", "flow");
    string lyricId = GetStringArg(args, "--lyric-style", "big-line");
    float thickness = GetFloatArg(args, "--thickness", 32f);
    float brightness = GetFloatArg(args, "--brightness", 0.95f);
    float speed = GetFloatArg(args, "--speed", 1.0f);
    double seconds = GetFloatArg(args, "--seconds", 0f);
    bool alwaysOn = args.Contains("--always-on", StringComparer.OrdinalIgnoreCase);

    var monitor = MonitorHelper.ResolveMonitor(monitorIndex);
    Console.WriteLine($"MDim Live — {monitor.DisplayLabel} | light={styleId} | lyric={lyricId}");
    Console.WriteLine(alwaysOn
        ? "Mode: always-on (stays active even when paused)."
        : "Mode: auto-sleep (draws nothing when music is paused).");
    Console.WriteLine(seconds > 0 ? $"Auto-closing in {seconds:F1}s..." : "Press Ctrl+C to exit.");

    using var cts = new CancellationTokenSource();
    if (seconds > 0)
        cts.CancelAfter(TimeSpan.FromSeconds(seconds));

    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

    using var audio = new WasapiLoopbackAnalyzer();
    audio.Start();

    using var lrclib = new LrclibClient();
    using var media = new GsmtcNowPlayingSource();
    using var window = new OverlayWindow(monitor);
    using var renderer = new OverlayRenderer(window, audioAnalyzer: audio);

    renderer.UpdateState(s =>
    {
        s.SongPositionProvider = () => media.Current?.GetExtrapolatedPosition(DateTimeOffset.UtcNow).TotalSeconds ?? 0.0;
    });

    string? lastTrackKey = null;

    async Task ApplySnapshotAsync(NowPlayingSnapshot? snap)
    {
        bool playing = alwaysOn || (snap?.IsPlaying ?? false);
        renderer.UpdateState(s =>
        {
            s.IsActive = playing;
            s.ShowGlow = true;
            s.ShowLyrics = true;
            s.LightStyleId = styleId;
            s.LyricStyleId = lyricId;
            s.Thickness = thickness;
            s.Brightness = brightness;
            s.Speed = speed;
        });

        string key = snap?.TrackKey ?? string.Empty;
        if (snap is not null && !string.Equals(key, lastTrackKey, StringComparison.Ordinal))
        {
            lastTrackKey = key;
            renderer.UpdateState(s => s.Lyrics = LyricDocument.Empty);

            var colorTask = ThumbnailColorReader.ExtractTripletAsync(snap.ThumbnailBytes, cts.Token);
            var lyricsTask = lrclib.FetchLyricsAsync(snap, cts.Token);
            await Task.WhenAll(colorTask, lyricsTask);

            var (c0, c1, c2) = colorTask.Result;
            var doc = lyricsTask.Result;

            // Only apply if track hasn't changed while fetching.
            if (string.Equals(lastTrackKey, key, StringComparison.Ordinal))
            {
                renderer.UpdateState(s =>
                {
                    s.Color0 = c0;
                    s.Color1 = c1;
                    s.Color2 = c2;
                    s.Lyrics = doc;
                });

                Console.WriteLine($"[{snap.State}] [{snap.FriendlyPlayerName}] {snap.FormatSummary()}  colors={c0.ToHex()} {c1.ToHex()} {c2.ToHex()}  lyrics={doc.Kind} ({doc.Lines.Count} lines, {doc.Source})");
            }
        }
    }

    media.TrackChanged += (_, snap) =>
    {
        if (!cts.IsCancellationRequested)
            _ = Task.Run(async () =>
            {
                try { await ApplySnapshotAsync(snap); }
                catch (OperationCanceledException) { }
            });
    };

    await media.StartAsync(cts.Token);
    await ApplySnapshotAsync(media.Current);
    renderer.Start();

    try
    {
        await Task.Delay(Timeout.Infinite, cts.Token);
    }
    catch (OperationCanceledException)
    {
        // Clean exit.
    }

    audio.Stop();
    Console.WriteLine(renderer.Sync.FormatSummary());
    Console.WriteLine("Live overlay closed.");
}

static void RunOverlayDemo(string[] args)
{
    MonitorHelper.EnablePerMonitorV2Dpi();
    int monitorIndex = GetIntArg(args, "--monitor", 0);
    string styleId = GetStringArg(args, "--style", "still");
    float thickness = GetFloatArg(args, "--thickness", 32f);
    float brightness = GetFloatArg(args, "--brightness", 0.9f);
    float speed = GetFloatArg(args, "--speed", 1.0f);
    double seconds = GetFloatArg(args, "--seconds", 0f);

    var monitor = MonitorHelper.ResolveMonitor(monitorIndex);
    Console.WriteLine($"MDim Overlay — {monitor.DisplayLabel} ({monitor.DeviceName}) | style={styleId}");
    Console.WriteLine($"Thickness={thickness:F0}px  Brightness={brightness:F2}  Speed={speed:F2}  Click-through=ON");
    Console.WriteLine(seconds > 0 ? $"Auto-closing in {seconds:F1}s..." : "Press Ctrl+C to exit.");

    using var exit = new ManualResetEventSlim(false);
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; exit.Set(); };

    using var audio = new WasapiLoopbackAnalyzer();
    if (!string.Equals(styleId, "still", StringComparison.OrdinalIgnoreCase))
        audio.Start();

    using var window = new OverlayWindow(monitor);
    using var renderer = new OverlayRenderer(window, audioAnalyzer: audio);
    renderer.UpdateState(s =>
    {
        s.IsActive = true;
        s.ShowGlow = true;
        s.ShowLyrics = false;
        s.LightStyleId = styleId;
        s.Thickness = thickness;
        s.Brightness = brightness;
        s.Speed = speed;
    });
    renderer.Start();

    if (seconds > 0)
        exit.Wait(TimeSpan.FromSeconds(seconds));
    else
        exit.Wait();

    audio.Stop();
    Console.WriteLine("Overlay closed.");
}

static string GetStringArg(string[] args, string name, string fallback)
{
    int idx = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
    return idx >= 0 && idx + 1 < args.Length ? args[idx + 1] : fallback;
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
