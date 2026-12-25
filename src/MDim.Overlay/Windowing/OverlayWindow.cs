using System.Runtime.InteropServices;

namespace MDim.Overlay.Windowing;

/// <summary>
/// Owns a transparent, always-on-top, click-through Win32 window with no taskbar or Alt+Tab entry.
/// Runs its own message loop thread so callers (CLI or WPF) stay decoupled.
/// </summary>
public sealed class OverlayWindow : IDisposable
{
    private const string WindowClassName = "MDimOverlayWindowClass";

    private readonly ManualResetEventSlim _ready = new(false);
    private readonly Lock _stateLock = new();

    private Thread? _thread;
    private nint _hwnd;
    private NativeMethods.WndProc? _wndProcDelegate;
    private MonitorDescriptor _monitor;
    private int _pendingMonitorIndex = -1;
    private bool _disposed;
    private Exception? _startupError;

    public nint Handle => Volatile.Read(ref _hwnd);

    public MonitorDescriptor CurrentMonitor
    {
        get { lock (_stateLock) return _monitor; }
        private set { lock (_stateLock) _monitor = value; }
    }

    public event EventHandler<MonitorDescriptor>? BoundsOrDpiChanged;
    public event EventHandler? DisplaysChanged;

    public OverlayWindow(MonitorDescriptor initialMonitor)
    {
        _monitor = initialMonitor;
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_thread is not null)
            return;

        _thread = new Thread(RunMessageLoop)
        {
            IsBackground = true,
            Name = "MDim.OverlayWindow"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();

        _ready.Wait();
        if (_startupError is not null)
            throw new InvalidOperationException("Failed to create overlay window.", _startupError);
    }

    public void MoveToMonitor(int monitorIndex)
    {
        Volatile.Write(ref _pendingMonitorIndex, monitorIndex);
        var hwnd = Handle;
        if (hwnd != nint.Zero)
            NativeMethods.PostMessageW(hwnd, NativeMethods.WM_APP_MOVE_MONITOR, 0, 0);
    }

    public void EnsureTopMost()
    {
        var hwnd = Handle;
        if (hwnd != nint.Zero)
        {
            NativeMethods.SetWindowPos(
                hwnd,
                NativeMethods.HWND_TOPMOST,
                0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }
    }

    private void RunMessageLoop()
    {
        try
        {
            MonitorHelper.EnablePerMonitorV2Dpi();

            nint hInstance = NativeMethods.GetModuleHandleW(null);
            _wndProcDelegate = WindowProc;

            var wc = new NativeMethods.WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEXW>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
                hInstance = hInstance,
                lpszClassName = WindowClassName
            };

            ushort atom = NativeMethods.RegisterClassExW(ref wc);
            if (atom == 0)
            {
                int err = Marshal.GetLastWin32Error();
                const int ERROR_CLASS_ALREADY_EXISTS = 1410;
                if (err != ERROR_CLASS_ALREADY_EXISTS)
                    throw new System.ComponentModel.Win32Exception(err, "RegisterClassExW failed.");
            }

            var mon = CurrentMonitor;
            // WS_EX_LAYERED + WS_EX_TRANSPARENT is required by Win32 for cross-process mouse click-through.
            uint exStyle =
                NativeMethods.WS_EX_TOPMOST |
                NativeMethods.WS_EX_TOOLWINDOW |
                NativeMethods.WS_EX_LAYERED |
                NativeMethods.WS_EX_TRANSPARENT |
                NativeMethods.WS_EX_NOACTIVATE |
                NativeMethods.WS_EX_NOREDIRECTIONBITMAP;

            nint hwnd = NativeMethods.CreateWindowExW(
                exStyle,
                WindowClassName,
                "MDim Overlay",
                NativeMethods.WS_POPUP,
                mon.Left,
                mon.Top,
                mon.Width,
                mon.Height,
                nint.Zero,
                nint.Zero,
                hInstance,
                nint.Zero);

            if (hwnd == nint.Zero)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "CreateWindowExW failed.");

            Volatile.Write(ref _hwnd, hwnd);
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOWNOACTIVATE);
            NativeMethods.SetWindowPos(
                hwnd,
                NativeMethods.HWND_TOPMOST,
                mon.Left,
                mon.Top,
                mon.Width,
                mon.Height,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        }
        catch (Exception ex)
        {
            _startupError = ex;
            _ready.Set();
            return;
        }

        _ready.Set();

        while (NativeMethods.GetMessageW(out var msg, nint.Zero, 0, 0) > 0)
        {
            NativeMethods.TranslateMessage(ref msg);
            NativeMethods.DispatchMessageW(ref msg);
        }

        Volatile.Write(ref _hwnd, nint.Zero);
    }

    private nint WindowProc(nint hWnd, uint msg, nuint wParam, nint lParam)
    {
        switch (msg)
        {
            case NativeMethods.WM_APP_MOVE_MONITOR:
            {
                int idx = Interlocked.Exchange(ref _pendingMonitorIndex, -1);
                if (idx >= 0)
                {
                    var next = MonitorHelper.ResolveMonitor(idx);
                    ApplyMonitor(hWnd, next);
                }
                return nint.Zero;
            }

            case NativeMethods.WM_DPICHANGED:
            {
                var updated = MonitorHelper.ResolveMonitor(CurrentMonitor.Index, CurrentMonitor.DeviceName);
                ApplyMonitor(hWnd, updated);
                return nint.Zero;
            }

            case NativeMethods.WM_DISPLAYCHANGE:
            {
                var updated = MonitorHelper.ResolveMonitor(CurrentMonitor.Index, CurrentMonitor.DeviceName);
                ApplyMonitor(hWnd, updated);
                DisplaysChanged?.Invoke(this, EventArgs.Empty);
                return nint.Zero;
            }

            case NativeMethods.WM_NCHITTEST:
                return NativeMethods.HTTRANSPARENT;

            case NativeMethods.WM_CLOSE:
                NativeMethods.DestroyWindow(hWnd);
                return nint.Zero;

            case NativeMethods.WM_DESTROY:
                NativeMethods.PostQuitMessage(0);
                return nint.Zero;
        }

        return NativeMethods.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void ApplyMonitor(nint hWnd, MonitorDescriptor mon)
    {
        CurrentMonitor = mon;
        NativeMethods.SetWindowPos(
            hWnd,
            NativeMethods.HWND_TOPMOST,
            mon.Left,
            mon.Top,
            mon.Width,
            mon.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

        BoundsOrDpiChanged?.Invoke(this, mon);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        var hwnd = Handle;
        if (hwnd != nint.Zero)
            NativeMethods.PostMessageW(hwnd, NativeMethods.WM_CLOSE, 0, 0);

        _thread?.Join(TimeSpan.FromSeconds(2));
        _ready.Dispose();
    }
}
