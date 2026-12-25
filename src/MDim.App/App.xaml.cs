using System.Threading;
using System.Windows;
using MDim.App.Services;
using MDim.App.ViewModels;
using MDim.App.Views;

namespace MDim.App;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private AppController? _controller;
    private TrayIconService? _tray;
    private SettingsWindow? _settingsWindow;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Local\MDimSingleInstanceMutex", out bool isNew);
        if (!isNew)
        {
            Shutdown();
            return;
        }

        _controller = new AppController();
        var vm = new SettingsViewModel(_controller);
        _settingsWindow = new SettingsWindow(vm, ExitCleanly);
        _tray = new TrayIconService(_controller, OpenSettings, ExitCleanly);

        await _controller.StartAsync();

        bool startInTray = e.Args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
        if (!startInTray)
            OpenSettings();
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
            _settingsWindow?.ForceClose();
            _tray?.Dispose();
            _controller?.Dispose();
            _singleInstance?.Dispose();
            Shutdown();
        });
    }
}
