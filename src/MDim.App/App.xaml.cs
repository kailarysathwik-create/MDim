using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using MDim.App.Services;
using MDim.App.ViewModels;
using MDim.App.Views;
using MDim.Overlay.Windowing;

namespace MDim.App;

public partial class App : Application
{
    private const string MutexName = @"Local\MDimSingleInstanceMutex";
    private const string WakeEventName = @"Local\MDimActivateSettingsEvent";

    private Mutex? _singleInstance;
    private EventWaitHandle? _wakeEvent;
    private CancellationTokenSource? _wakeCts;
    private AppController? _controller;
    private TrayIconService? _tray;
    private SettingsWindow? _settingsWindow;
    private readonly List<NightModeWindow> _nightWindows = [];
    private StatusSnapshot? _latestStatus;
    private bool _exitingNightMode;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        InstallExceptionHandlers();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => PowerKeepAwake.Release();

        _singleInstance = new Mutex(true, MutexName, out bool isNew);
        if (!isNew)
        {
            try
            {
                using var existing = EventWaitHandle.OpenExisting(WakeEventName);
                existing.Set();
            }
            catch
            {
                // Existing instance may still be initializing or shutting down.
            }
            Shutdown();
            return;
        }

        _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
        _wakeCts = new CancellationTokenSource();
        StartWakeListener(_wakeEvent, _wakeCts.Token);

        try
        {
            AppLogger.Info($"Starting MDim v{UpdateChecker.GetCurrentVersionString()} (args: {string.Join(' ', e.Args)})");
            _controller = new AppController();
            _controller.NightModeRequested += (_, enable) =>
                Dispatcher.InvokeAsync(() => { if (enable) EnterNightMode(); else ExitNightMode(lockSession: true); });
            _controller.StatusChanged += (_, snap) =>
                Dispatcher.InvokeAsync(() =>
                {
                    _latestStatus = snap;
                    foreach (var nw in _nightWindows)
                        nw.UpdatePlaybackInfo(snap.TrackLine, snap.IsPlaying);
                });

            var vm = new SettingsViewModel(_controller);
            _settingsWindow = new SettingsWindow(vm, ExitCleanly);
            _tray = new TrayIconService(_controller, OpenSettings, ExitCleanly);

            await _controller.StartAsync();

            bool startInTray = e.Args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
            if (!startInTray)
                OpenSettings();
        }
        catch (Exception ex)
        {
            PowerKeepAwake.Release();
            AppLogger.Error("Startup failed", ex);
            MessageBox.Show(
                $"MDim encountered an error while starting.\n\nDetails were saved to:\n{AppLogger.LogPath}\n\n{ex.Message}",
                "MDim — Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            ExitCleanly();
        }
    }

    private void EnterNightMode()
    {
        if (_controller is null || _controller.IsNightMode || _nightWindows.Count > 0)
            return;

        AppLogger.Info("Entering Night Mode");
        _settingsWindow?.Hide();
        PowerKeepAwake.Acquire();
        _controller.SetNightModeActive(true);

        var monitors = MonitorHelper.GetMonitors();
        if (monitors.Count == 0)
            monitors = [MonitorHelper.ResolveMonitor(0)];

        int primaryIdx = _controller.Settings.MonitorIndex;
        if (!monitors.Any(m => m.Index == primaryIdx))
            primaryIdx = monitors[0].Index;

        foreach (var mon in monitors)
        {
            bool showInfo = mon.Index == primaryIdx;
            var win = new NightModeWindow(
                mon,
                showInfo,
                exitAndLock: () => ExitNightMode(lockSession: true),
                ensureOverlayOnTop: () => _controller?.EnsureOverlayOnTop());

            if (_latestStatus is not null)
                win.UpdatePlaybackInfo(_latestStatus.TrackLine, _latestStatus.IsPlaying);

            _nightWindows.Add(win);
            win.Show();
        }

        _controller.EnsureOverlayOnTop();
    }

    private void ExitNightMode(bool lockSession)
    {
        if (_exitingNightMode || _nightWindows.Count == 0)
            return;

        _exitingNightMode = true;
        try
        {
            AppLogger.Info($"Exiting Night Mode (lock={lockSession})");
            foreach (var win in _nightWindows)
                win.CloseImmediately();
            _nightWindows.Clear();

            _controller?.SetNightModeActive(false);
            PowerKeepAwake.Release();

            if (lockSession)
                PowerKeepAwake.LockSession();
        }
        finally
        {
            _exitingNightMode = false;
        }
    }

    private void InstallExceptionHandlers()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            PowerKeepAwake.Release();
            AppLogger.Error("Unhandled UI exception", args.Exception);
            args.Handled = true;
            MessageBox.Show(
                $"MDim hit an unexpected error and tried to keep running.\n\nLog: {AppLogger.LogPath}\n\n{args.Exception.Message}",
                "MDim — Unexpected Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            PowerKeepAwake.Release();
            AppLogger.Error("Unhandled domain exception", args.ExceptionObject as Exception);
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLogger.Error("Unobserved background task exception", args.Exception);
            args.SetObserved();
        };
    }

    private void StartWakeListener(EventWaitHandle wakeEvent, CancellationToken ct)
    {
        Task.Run(() =>
        {
            while (!ct.IsCancellationRequested)
            {
                if (wakeEvent.WaitOne(500) && !ct.IsCancellationRequested)
                    OpenSettings();
            }
        }, ct);
    }

    private void OpenSettings()
    {
        Dispatcher.Invoke(() =>
        {
            if (_settingsWindow is null || _controller?.IsNightMode == true)
                return;

            if (!_settingsWindow.IsVisible)
                _settingsWindow.Show();

            if (_settingsWindow.WindowState == WindowState.Minimized)
                _settingsWindow.WindowState = WindowState.Normal;

            _settingsWindow.Activate();
        });
    }

    private void ExitCleanly()
    {
        Dispatcher.Invoke(() =>
        {
            AppLogger.Info("Exiting MDim cleanly");
            ExitNightMode(lockSession: false);
            PowerKeepAwake.Release();
            _wakeCts?.Cancel();
            _settingsWindow?.ForceClose();
            _tray?.Dispose();
            _controller?.Dispose();
            _wakeEvent?.Dispose();
            _wakeCts?.Dispose();
            _singleInstance?.Dispose();
            Shutdown();
        });
    }
}
