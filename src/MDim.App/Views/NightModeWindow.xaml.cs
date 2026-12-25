using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using MDim.Overlay.Windowing;

namespace MDim.App.Views;

/// <summary>
/// Full-screen black Night Mode backdrop window for one monitor.
/// Hides the cursor, captures mouse/keyboard focus, gently shifts static text to protect OLED/LCD panels,
/// and exits + locks Windows after holding Esc for 2 seconds.
/// Never blocks Ctrl+Alt+Del or builds a custom password screen.
/// </summary>
public partial class NightModeWindow : Window
{
    private const double EscHoldSeconds = 2.0;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private readonly MonitorDescriptor _monitor;
    private readonly bool _showInfo;
    private readonly Action _exitAndLock;
    private readonly Action _ensureOverlayOnTop;
    private readonly DispatcherTimer _tickTimer;
    private readonly Stopwatch _escWatch = new();
    private readonly Stopwatch _driftWatch = Stopwatch.StartNew();

    private bool _escHeld;
    private bool _exitTriggered;
    private bool _allowClose;

    public NightModeWindow(
        MonitorDescriptor monitor,
        bool showInfo,
        Action exitAndLock,
        Action ensureOverlayOnTop)
    {
        InitializeComponent();
        _monitor = monitor;
        _showInfo = showInfo;
        _exitAndLock = exitAndLock;
        _ensureOverlayOnTop = ensureOverlayOnTop;

        InfoLayer.Visibility = showInfo ? Visibility.Visible : Visibility.Collapsed;

        // Place using exact physical pixel coordinates via Win32 on Loaded for Per-Monitor DPI accuracy.
        Loaded += OnLoaded;
        Activated += (_, _) =>
        {
            Focus();
            _ensureOverlayOnTop();
        };
        PreviewMouseDown += (_, _) => _ensureOverlayOnTop();
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewKeyUp += OnPreviewKeyUp;
        Closing += (_, e) => { if (!_allowClose) e.Cancel = true; };

        _tickTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _tickTimer.Tick += OnTick;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != nint.Zero)
        {
            const uint SWP_SHOWWINDOW = 0x0040;
            SetWindowPos(hwnd, new nint(-1), _monitor.Left, _monitor.Top, _monitor.Width, _monitor.Height, SWP_SHOWWINDOW);
        }

        Focus();
        Mouse.OverrideCursor = Cursors.None;
        _ensureOverlayOnTop();
        if (_showInfo)
            _tickTimer.Start();
    }

    public void UpdatePlaybackInfo(string trackSummary, bool isPlaying)
    {
        if (!_showInfo)
            return;

        string clock = DateTime.Now.ToString("HH:mm");
        string date = DateTime.Now.ToString("ddd, dd MMM");
        IdleTimeText.Text = clock;
        IdleDateText.Text = date;
        MiniClockText.Text = clock;

        string label = string.IsNullOrWhiteSpace(trackSummary) || trackSummary == "(nothing playing)"
            ? "Night Mode · Waiting for music"
            : trackSummary;

        IdleTrackText.Text = isPlaying ? label : $"{label} · Paused";
        MiniTrackText.Text = label;

        IdleClockPanel.Visibility = isPlaying ? Visibility.Collapsed : Visibility.Visible;
        PlayingFooterPanel.Visibility = isPlaying ? Visibility.Visible : Visibility.Collapsed;
    }

    public void CloseImmediately()
    {
        _allowClose = true;
        _tickTimer.Stop();
        Mouse.OverrideCursor = null;
        Close();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (!_escHeld)
            {
                _escHeld = true;
                _escWatch.Restart();
            }
            e.Handled = true;
        }
        // Media keys and volume keys are intentionally untouched so they keep working normally.
    }

    private void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _escHeld = false;
            _escWatch.Reset();
            EscProgressPanel.Opacity = 0;
            EscProgressBar.Width = 0;
            e.Handled = true;
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        // Keep clock text fresh.
        string clock = DateTime.Now.ToString("HH:mm");
        IdleTimeText.Text = clock;
        MiniClockText.Text = clock;
        IdleDateText.Text = DateTime.Now.ToString("ddd, dd MMM");

        // Gentle burn-in protection pixel shift over ~90 seconds.
        double t = _driftWatch.Elapsed.TotalSeconds;
        double sx = Math.Sin(t * 0.07) * 26.0;
        double sy = Math.Cos(t * 0.05) * 16.0;
        IdleShift.X = sx;
        IdleShift.Y = sy;
        PlayingShift.X = sx * 0.7;
        PlayingShift.Y = sy * 0.5;
        HintShift.X = -sx * 0.5;
        HintShift.Y = -sy * 0.3;
        StaticHintShift.X = sx * 0.4;

        // Smooth Esc-hold exit progress bar.
        if (_escHeld && !_exitTriggered)
        {
            double held = _escWatch.Elapsed.TotalSeconds;
            double frac = Math.Clamp(held / EscHoldSeconds, 0.0, 1.0);
            EscProgressPanel.Opacity = Math.Min(1.0, frac * 3.5);
            EscProgressBar.Width = 220.0 * frac;

            if (held >= EscHoldSeconds)
            {
                _exitTriggered = true;
                _tickTimer.Stop();
                _exitAndLock();
            }
        }
    }
}
