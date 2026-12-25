using System.Runtime.InteropServices;

namespace MDim.Overlay.Windowing;

public sealed record MonitorDescriptor(
    int Index,
    string DeviceName,
    int Left,
    int Top,
    int Width,
    int Height,
    uint DpiX,
    uint DpiY,
    bool IsPrimary,
    int WorkLeft = 0,
    int WorkTop = 0,
    int WorkWidth = 0,
    int WorkHeight = 0)
{
    public float DpiScale => DpiX > 0 ? DpiX / 96f : 1f;

    public int EffectiveWorkLeft => WorkWidth > 0 ? WorkLeft : Left;
    public int EffectiveWorkTop => WorkHeight > 0 ? WorkTop : Top;
    public int EffectiveWorkWidth => WorkWidth > 0 ? WorkWidth : Width;
    public int EffectiveWorkHeight => WorkHeight > 0 ? WorkHeight : Height;

    public float WorkCenterXDip => ((EffectiveWorkLeft - Left) + EffectiveWorkWidth * 0.5f) / DpiScale;
    public float WorkCenterYDip => ((EffectiveWorkTop - Top) + EffectiveWorkHeight * 0.5f) / DpiScale;

    public string DisplayLabel =>
        $"{Index + 1}: {Width}×{Height} ({(int)Math.Round(DpiScale * 100)}%){(IsPrimary ? " [Primary]" : "")}";

    public override string ToString() => DisplayLabel;
}

public static class MonitorHelper
{
    public static void EnablePerMonitorV2Dpi()
    {
        try
        {
            NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        }
        catch
        {
            // Ignore if already configured by app.manifest or host process.
        }
    }

    public static IReadOnlyList<MonitorDescriptor> GetMonitors()
    {
        var raw = new List<(string Device, NativeMethods.RECT Bounds, NativeMethods.RECT Work, uint DpiX, uint DpiY, bool Primary)>();

        bool Callback(nint hMonitor, nint hdcMonitor, ref NativeMethods.RECT lprcMonitor, nint dwData)
        {
            var info = new NativeMethods.MONITORINFOEXW
            {
                cbSize = (uint)Marshal.SizeOf<NativeMethods.MONITORINFOEXW>()
            };

            if (!NativeMethods.GetMonitorInfoW(hMonitor, ref info))
                return true;

            uint dpiX = 96, dpiY = 96;
            try
            {
                if (NativeMethods.GetDpiForMonitor(hMonitor, NativeMethods.MDT_EFFECTIVE_DPI, out uint x, out uint y) == 0 && x > 0)
                {
                    dpiX = x;
                    dpiY = y;
                }
            }
            catch
            {
                // Fallback to 96 DPI if shcore query fails.
            }

            bool isPrimary = (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0;
            raw.Add((info.szDevice, info.rcMonitor, info.rcWork, dpiX, dpiY, isPrimary));
            return true;
        }

        NativeMethods.EnumDisplayMonitors(nint.Zero, nint.Zero, Callback, nint.Zero);

        // Sort primary first, then left-to-right, top-to-bottom for deterministic indexing.
        var ordered = raw
            .OrderByDescending(m => m.Primary)
            .ThenBy(m => m.Bounds.Left)
            .ThenBy(m => m.Bounds.Top)
            .ToList();

        var result = new List<MonitorDescriptor>(ordered.Count);
        for (int i = 0; i < ordered.Count; i++)
        {
            var m = ordered[i];
            result.Add(new MonitorDescriptor(
                i,
                m.Device,
                m.Bounds.Left,
                m.Bounds.Top,
                m.Bounds.Width,
                m.Bounds.Height,
                m.DpiX,
                m.DpiY,
                m.Primary,
                m.Work.Left,
                m.Work.Top,
                m.Work.Width,
                m.Work.Height));
        }

        return result;
    }

    public static MonitorDescriptor ResolveMonitor(int monitorIndex, string? deviceName = null)
    {
        var monitors = GetMonitors();
        if (monitors.Count == 0)
            return new MonitorDescriptor(0, "PRIMARY", 0, 0, 1920, 1080, 96, 96, true);

        if (!string.IsNullOrWhiteSpace(deviceName))
        {
            var match = monitors.FirstOrDefault(m =>
                string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
                return match;
        }

        if (monitorIndex >= 0 && monitorIndex < monitors.Count)
            return monitors[monitorIndex];

        return monitors[0];
    }
}
