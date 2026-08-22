using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;
using MSReceiver.Services;
using MSReceiver.ViewModels;
using MSReceiver.Views;

namespace MSReceiver;

public partial class App : System.Windows.Application
{
    private Forms.NotifyIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private MainViewModel? _viewModel;
    private bool _isExiting;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var settingsService = new SettingsService();
        var settings = await settingsService.LoadAsync();
        var notificationService = new NotificationService(() => settings.NotificationsEnabled);
        var receiver = new FileReceiverService(notificationService);
        var deviceService = new DeviceService();
        var tokenStorage = new ProtectedTokenStorage();
        var apiService = new ApiService(tokenStorage);
        var pairingService = new PairingService(apiService);
        var startupService = new StartupService();

        _viewModel = new MainViewModel(
            settingsService, deviceService, pairingService, apiService, receiver,
            notificationService, startupService, settings);
        _mainWindow = new MainWindow { DataContext = _viewModel };
        _mainWindow.Closing += MainWindow_Closing;
        ConfigureTrayIcon();
        _mainWindow.Show();
        await _viewModel.InitializeAsync();
    }

    private void ConfigureTrayIcon()
    {
        _trayIcon = new Forms.NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "MS Receiver",
            Visible = true,
            ContextMenuStrip = new Forms.ContextMenuStrip()
        };
        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
        _trayIcon.ContextMenuStrip.Items.Add("Open MS Receiver", null, (_, _) => ShowMainWindow());
        _trayIcon.ContextMenuStrip.Items.Add("Open Received Folder", null, (_, _) => _viewModel?.OpenReceivedFolder());
        _trayIcon.ContextMenuStrip.Items.Add(new Forms.ToolStripSeparator());
        _trayIcon.ContextMenuStrip.Items.Add("Exit", null, (_, _) => ExitApplication());
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_isExiting) return;
        e.Cancel = true;
        _mainWindow?.Hide();
        _trayIcon?.ShowBalloonTip(1500, "MS Receiver", "MS Receiver is still running in the background.", Forms.ToolTipIcon.Info);
    }

    private void ShowMainWindow()
    {
        _mainWindow?.Show();
        if (_mainWindow is not null)
        {
            _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();
        }
    }

    private void ExitApplication()
    {
        _isExiting = true;
        if (_trayIcon is not null) _trayIcon.Visible = false;
        _trayIcon?.Dispose();
        _mainWindow?.Close();
        Shutdown();
    }
}
