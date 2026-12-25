using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using MDim.App.Services;
using MDim.App.ViewModels;
using MDim.App.Views;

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

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        InstallExceptionHandlers();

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
            AppLogger.Info($"Starting MDim v1.0.0 (args: {string.Join(' ', e.Args)})");
            _controller = new AppController();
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
            AppLogger.Error("Startup failed", ex);
            MessageBox.Show(
                $"MDim encountered an error while starting.\n\nDetails were saved to:\n{AppLogger.LogPath}\n\n{ex.Message}",
                "MDim — Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            ExitCleanly();
        }
    }

    private void InstallExceptionHandlers()
    {
        DispatcherUnhandledException += (_, args) =>
        {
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
            if (_settingsWindow is null)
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
