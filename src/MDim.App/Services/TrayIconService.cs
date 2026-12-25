using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using MDim.Core.Styles;
using MDim.Overlay.Windowing;

namespace MDim.App.Services;

/// <summary>
/// Pure Win32 system tray icon via Shell_NotifyIconW + native popup menu.
/// Avoids pulling System.Windows.Forms into the single-file publish executable.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private const uint WM_TRAY = 0x8000 + 42;
    private const uint WM_LBUTTONDBLCLK = 0x0203;
    private const uint WM_RBUTTONUP = 0x0205;
    private const uint WM_CONTEXTMENU = 0x007B;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_DELETE = 0x00000002;
    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;

    private const uint MF_STRING = 0x00000000;
    private const uint MF_CHECKED = 0x00000008;
    private const uint MF_SEPARATOR = 0x00000800;
    private const uint MF_POPUP = 0x00000010;
    private const uint TPM_RETURNCMD = 0x0100;
    private const uint TPM_RIGHTBUTTON = 0x0002;

    private const int CMD_SETTINGS = 1;
    private const int CMD_TOGGLE_GLOW = 2;
    private const int CMD_TOGGLE_LYRICS = 3;
    private const int CMD_TOGGLE_DESKTOP = 4;
    private const int CMD_TOGGLE_FOCUS_DIM = 7;
    private const int CMD_TOGGLE_FISHEYE = 10;
    private const int CMD_TOGGLE_THEME = 11;
    private const int CMD_NIGHT_MODE = 8;
    private const int CMD_TOGGLE_PREVIEW = 5;
    private const int CMD_TOGGLE_STARTUP = 6;
    private const int CMD_EXIT = 9;
    private const int CMD_LIGHT_BASE = 100;
    private const int CMD_LYRIC_BASE = 200;
    private const int CMD_MONITOR_BASE = 300;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint LoadImageW(nint hInst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint hIcon);

    [DllImport("user32.dll")]
    private static extern nint CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(nint hMenu, uint uFlags, nuint uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(nint hmenu, uint fuFlags, int x, int y, nint hwnd, nint lptpm);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(nint hMenu);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    private readonly AppController _controller;
    private readonly HwndSource _source;
    private readonly Action _openSettings;
    private readonly Action _exitApp;
    private readonly string? _tempIconPath;
    private nint _hIcon;
    private NOTIFYICONDATAW _nid;
    private bool _added;
    private bool _disposed;

    public TrayIconService(AppController controller, Action openSettings, Action exitApp)
    {
        _controller = controller;
        _openSettings = openSettings;
        _exitApp = exitApp;

        var p = new HwndSourceParameters("MDimTrayMessageWindow")
        {
            Width = 0,
            Height = 0,
            ParentWindow = new nint(-3)
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);

        (_hIcon, _tempIconPath) = LoadTrayIcon();

        _nid = new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _source.Handle,
            uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = WM_TRAY,
            hIcon = _hIcon,
            szTip = "MDim — Musical Dimension"
        };

        _added = Shell_NotifyIconW(NIM_ADD, ref _nid);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WM_TRAY)
        {
            uint evt = (uint)(lParam.ToInt64() & 0xFFFF);
            if (evt == WM_LBUTTONDBLCLK)
            {
                _openSettings();
                handled = true;
            }
            else if (evt == WM_RBUTTONUP || evt == WM_CONTEXTMENU)
            {
                ShowMenu();
                handled = true;
            }
        }
        return nint.Zero;
    }

    private void ShowMenu()
    {
        var s = _controller.Settings;
        var lightStyles = _controller.LightStyles;
        var lyricStyles = _controller.LyricStyles;
        var monitors = MonitorHelper.GetMonitors();

        nint menu = CreatePopupMenu();
        nint lightSub = CreatePopupMenu();
        nint lyricSub = CreatePopupMenu();
        nint monSub = CreatePopupMenu();

        try
        {
            AppendMenuW(menu, MF_STRING, CMD_SETTINGS, "Open Settings...");
            AppendMenuW(menu, MF_SEPARATOR, 0, null);
            AppendMenuW(menu, MF_STRING | (s.ShowGlow ? MF_CHECKED : 0), CMD_TOGGLE_GLOW, "Edge Glow");
            AppendMenuW(menu, MF_STRING | (s.ShowLyrics ? MF_CHECKED : 0), CMD_TOGGLE_LYRICS, "Lyrics Overlay");
            AppendMenuW(menu, MF_STRING | (s.LyricsOnDesktopOnly ? MF_CHECKED : 0), CMD_TOGGLE_DESKTOP, "Lyrics on Desktop Only");
            AppendMenuW(menu, MF_STRING | (s.FocusDimEnabled ? MF_CHECKED : 0), CMD_TOGGLE_FOCUS_DIM, "Focus Dim (Alt+D+F)");
            AppendMenuW(menu, MF_STRING | (s.FisheyeEnabled ? MF_CHECKED : 0), CMD_TOGGLE_FISHEYE, "Fisheye Shader (Alt+D+E)");
            AppendMenuW(menu, MF_STRING | (s.VisualTheme == VisualTheme.Cel ? MF_CHECKED : 0), CMD_TOGGLE_THEME, "Cel-Shaded Mode (vs Neon)");
            AppendMenuW(menu, MF_STRING | (_controller.IsPreviewMode ? MF_CHECKED : 0), CMD_TOGGLE_PREVIEW, "Preview Demo Track");
            AppendMenuW(menu, MF_STRING | (_controller.IsNightMode ? MF_CHECKED : 0), CMD_NIGHT_MODE, "Night Mode (Alt+D+M)");
            AppendMenuW(menu, MF_SEPARATOR, 0, null);

            for (int i = 0; i < lightStyles.Count; i++)
            {
                bool active = string.Equals(lightStyles[i].Id, s.LightStyleId, StringComparison.OrdinalIgnoreCase);
                AppendMenuW(lightSub, MF_STRING | (active ? MF_CHECKED : 0), (nuint)(CMD_LIGHT_BASE + i), lightStyles[i].DisplayName);
            }
            AppendMenuW(menu, MF_POPUP, (nuint)lightSub, "Light Style");

            for (int i = 0; i < lyricStyles.Count; i++)
            {
                bool active = string.Equals(lyricStyles[i].Id, s.LyricStyleId, StringComparison.OrdinalIgnoreCase);
                AppendMenuW(lyricSub, MF_STRING | (active ? MF_CHECKED : 0), (nuint)(CMD_LYRIC_BASE + i), lyricStyles[i].DisplayName);
            }
            AppendMenuW(menu, MF_POPUP, (nuint)lyricSub, "Lyric Style");

            for (int i = 0; i < monitors.Count; i++)
            {
                bool active = monitors[i].Index == s.MonitorIndex;
                AppendMenuW(monSub, MF_STRING | (active ? MF_CHECKED : 0), (nuint)(CMD_MONITOR_BASE + i), monitors[i].DisplayLabel);
            }
            AppendMenuW(menu, MF_POPUP, (nuint)monSub, "Monitor");

            AppendMenuW(menu, MF_SEPARATOR, 0, null);
            AppendMenuW(menu, MF_STRING | (s.StartWithWindows ? MF_CHECKED : 0), CMD_TOGGLE_STARTUP, "Start with Windows");
            AppendMenuW(menu, MF_SEPARATOR, 0, null);
            AppendMenuW(menu, MF_STRING, CMD_EXIT, "Exit MDim");

            GetCursorPos(out var pt);
            SetForegroundWindow(_source.Handle);
            int cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.X, pt.Y, _source.Handle, nint.Zero);
            HandleCommand(cmd, lightStyles, lyricStyles, monitors);
        }
        finally
        {
            DestroyMenu(lightSub);
            DestroyMenu(lyricSub);
            DestroyMenu(monSub);
            DestroyMenu(menu);
        }
    }

    private void HandleCommand(
        int cmd,
        IReadOnlyList<ILightStyle> lightStyles,
        IReadOnlyList<ILyricStyle> lyricStyles,
        IReadOnlyList<MonitorDescriptor> monitors)
    {
        if (cmd <= 0) return;

        switch (cmd)
        {
            case CMD_SETTINGS:
                _openSettings();
                break;
            case CMD_TOGGLE_GLOW:
                _controller.UpdateSettings(s => s.ShowGlow = !s.ShowGlow);
                break;
            case CMD_TOGGLE_LYRICS:
                _controller.UpdateSettings(s => s.ShowLyrics = !s.ShowLyrics);
                break;
            case CMD_TOGGLE_DESKTOP:
                _controller.UpdateSettings(s => s.LyricsOnDesktopOnly = !s.LyricsOnDesktopOnly);
                break;
            case CMD_TOGGLE_FOCUS_DIM:
                _controller.UpdateSettings(s => s.FocusDimEnabled = !s.FocusDimEnabled);
                break;
            case CMD_TOGGLE_FISHEYE:
                _controller.UpdateSettings(s => s.FisheyeEnabled = !s.FisheyeEnabled);
                break;
            case CMD_TOGGLE_THEME:
                _controller.UpdateSettings(s => s.VisualTheme = s.VisualTheme == VisualTheme.Cel ? VisualTheme.Neon : VisualTheme.Cel);
                break;
            case CMD_NIGHT_MODE:
                _controller.RequestToggleNightMode();
                break;
            case CMD_TOGGLE_PREVIEW:
                _controller.SetPreviewMode(!_controller.IsPreviewMode);
                break;
            case CMD_TOGGLE_STARTUP:
                _controller.UpdateSettings(s =>
                {
                    s.StartWithWindows = !s.StartWithWindows;
                    StartupRegistration.SetEnabled(s.StartWithWindows);
                });
                break;
            case CMD_EXIT:
                _exitApp();
                break;
            default:
                if (cmd >= CMD_LIGHT_BASE && cmd < CMD_LIGHT_BASE + lightStyles.Count)
                    _controller.UpdateSettings(s => s.LightStyleId = lightStyles[cmd - CMD_LIGHT_BASE].Id);
                else if (cmd >= CMD_LYRIC_BASE && cmd < CMD_LYRIC_BASE + lyricStyles.Count)
                    _controller.UpdateSettings(s => s.LyricStyleId = lyricStyles[cmd - CMD_LYRIC_BASE].Id);
                else if (cmd >= CMD_MONITOR_BASE && cmd < CMD_MONITOR_BASE + monitors.Count)
                {
                    var m = monitors[cmd - CMD_MONITOR_BASE];
                    _controller.SelectMonitor(m.Index, m.DeviceName);
                }
                break;
        }
    }

    private static (nint Icon, string? TempFile) LoadTrayIcon()
    {
        try
        {
            var streamInfo = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/MDim.ico"));
            if (streamInfo is not null)
            {
                string tmp = Path.Combine(Path.GetTempPath(), "mdim-tray.ico");
                using (var fs = File.Create(tmp))
                    streamInfo.Stream.CopyTo(fs);

                const uint IMAGE_ICON = 1;
                const uint LR_LOADFROMFILE = 0x0010;
                nint hIcon = LoadImageW(nint.Zero, tmp, IMAGE_ICON, 32, 32, LR_LOADFROMFILE);
                if (hIcon != nint.Zero)
                    return (hIcon, tmp);
            }
        }
        catch
        {
            // Ignore icon load failure.
        }
        return (nint.Zero, null);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_added)
            Shell_NotifyIconW(NIM_DELETE, ref _nid);
        if (_hIcon != nint.Zero)
            DestroyIcon(_hIcon);
        if (!string.IsNullOrEmpty(_tempIconPath) && File.Exists(_tempIconPath))
        {
            try { File.Delete(_tempIconPath); } catch { }
        }
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
