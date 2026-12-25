using System.ComponentModel;
using System.Windows;
using MDim.App.ViewModels;

namespace MDim.App.Views;

public partial class SettingsWindow : Window
{
    private bool _allowClose;
    private readonly Action _exitRequested;

    public SettingsWindow(SettingsViewModel viewModel, Action exitRequested)
    {
        InitializeComponent();
        DataContext = viewModel;
        _exitRequested = exitRequested;
    }

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private void OnHideClick(object sender, RoutedEventArgs e) => Hide();

    private void OnExitClick(object sender, RoutedEventArgs e) => _exitRequested();
}
