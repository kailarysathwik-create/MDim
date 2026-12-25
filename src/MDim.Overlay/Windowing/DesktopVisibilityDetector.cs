using System.Runtime.InteropServices;
using System.Text;

namespace MDim.Overlay.Windowing;

/// <summary>
/// Detects whether the desktop wallpaper/icons are visible in the center of the target monitor
/// (no normal, visible, uncloaked application window covering it).
/// Works reliably on Windows 10 and Windows 11 24H2/26300 without fragile WorkerW parenting.
/// </summary>
public static class DesktopVisibilityDetector
{
    private const int DWMWA_CLOAKED = 14;
    private const int GWL_EXSTYLE = -20;
    private const uint WS_EX_TOOLWINDOW = 0x00000080;

    private delegate bool EnumWindowsProc(nint hWnd, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hWnd, out NativeMethods.RECT lpRect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(nint hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLongW(nint hWnd, int nIndex);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    public static bool IsDesktopVisible(MonitorDescriptor monitor, nint ownOverlayHwnd)
    {
        // Define a centered check rectangle covering the lyric band inside the monitor's work area.
        int w = monitor.EffectiveWorkWidth;
        int h = monitor.EffectiveWorkHeight;
        int cx = monitor.EffectiveWorkLeft + w / 2;
        int cy = monitor.EffectiveWorkTop + h / 2;
        int halfCheckW = Math.Max(120, w / 4);
        int halfCheckH = Math.Max(80, h / 6);

        int zoneLeft = cx - halfCheckW;
        int zoneRight = cx + halfCheckW;
        int zoneTop = cy - halfCheckH;
        int zoneBottom = cy + halfCheckH;

        bool covered = false;
        var classBuf = new StringBuilder(64);

        EnumWindows((hWnd, _) =>
        {
            if (hWnd == ownOverlayHwnd)
                return true;

            if (!IsWindowVisible(hWnd) || IsIconic(hWnd))
                return true;

            int exStyle = GetWindowLongW(hWnd, GWL_EXSTYLE);
            if ((exStyle & (int)WS_EX_TOOLWINDOW) != 0)
                return true;

            // Ignore DWM-cloaked windows (other virtual desktops, suspended UWP frames).
            if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;

            if (!GetWindowRect(hWnd, out var r))
                return true;

            if (r.Width < 120 || r.Height < 80)
                return true;

            // Ignore desktop shell & taskbar windows.
            classBuf.Clear();
            if (GetClassNameW(hWnd, classBuf, classBuf.Capacity) > 0)
            {
                string cls = classBuf.ToString();
                if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
                    or "SysListView32" or "EdgeUiInputTopWndClass" or "DummyDWMListenerWindow"
                    or "Windows.UI.Core.CoreWindow")
                {
                    return true;
                }
            }

            // Check overlap with the centered lyric zone.
            bool overlaps = r.Left < zoneRight && r.Right > zoneLeft && r.Top < zoneBottom && r.Bottom > zoneTop;
            if (overlaps)
            {
                covered = true;
                return false; // Stop enumerating immediately once covered.
            }

            return true;
        }, nint.Zero);

        return !covered;
    }
}
