using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;
using MSReceiver.Helpers;
using MSReceiver.Interfaces;
using MSReceiver.Models;
using MSReceiver.Services;
using MSReceiver.Views;
using Forms = System.Windows.Forms;

namespace MSReceiver.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private readonly SettingsService _settingsService;
    private readonly PairingService _pairingService;
    private readonly IApiService _apiService;
    private readonly FileReceiverService _receiver;
    private readonly StartupService _startupService;
    private readonly AppSettings _settings;
    private ReceivedFile? _selectedFile;
    private string _statusMessage = string.Empty;
    private string _connectionStatus = "Not Connected";
    private bool _isConnected;

    public MainViewModel(SettingsService settingsService, DeviceService deviceService,
        PairingService pairingService, IApiService apiService, FileReceiverService receiver,
        NotificationService notificationService, StartupService startupService, AppSettings settings)
    {
        _settingsService = settingsService;
        _pairingService = pairingService;
        _apiService = apiService;
        _receiver = receiver;
        _startupService = startupService;
        _settings = settings;
        ComputerName = deviceService.ComputerName;
        PairCommand = new AsyncRelayCommand(OpenPairingWindowAsync, () => IsConnected);
        ChangeFolderCommand = new RelayCommand(ChangeFolder);
        OpenFolderCommand = new RelayCommand(OpenReceivedFolder);
        OpenFileCommand = new RelayCommand(OpenSelectedFile, () => SelectedFile is not null);
        DeleteFromListCommand = new RelayCommand(DeleteSelectedFromList, () => SelectedFile is not null);
        SimulateCommand = new AsyncRelayCommand(SimulateIncomingFileAsync);
    }

    public string ComputerName { get; }
    public string DeviceId => _settings.DeviceId;
    public string ConnectionStatus { get => _connectionStatus; private set => SetProperty(ref _connectionStatus, value); }
    public string ConnectionStatusColor => IsConnected ? "#15803D" : "#DC2626";
    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (!SetProperty(ref _isConnected, value)) return;
            OnPropertyChanged(nameof(ConnectionStatusColor));
            PairCommand.RaiseCanExecuteChanged();
        }
    }
    public string SaveFolder => _settings.SaveFolder;
    public ObservableCollection<ReceivedFile> ReceivedFiles { get; } = [];
    public bool HasNoFiles => ReceivedFiles.Count == 0;
    public AsyncRelayCommand PairCommand { get; }
    public RelayCommand ChangeFolderCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public RelayCommand OpenFileCommand { get; }
    public RelayCommand DeleteFromListCommand { get; }
    public AsyncRelayCommand SimulateCommand { get; }

    public ReceivedFile? SelectedFile
    {
        get => _selectedFile;
        set
        {
            if (!SetProperty(ref _selectedFile, value)) return;
            OpenFileCommand.RaiseCanExecuteChanged();
            DeleteFromListCommand.RaiseCanExecuteChanged();
        }
    }

    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    public bool StartWithWindows
    {
        get => _settings.StartWithWindows;
        set
        {
            if (_settings.StartWithWindows == value) return;
            try { _startupService.SetEnabled(value); _settings.StartWithWindows = value; }
            catch (Exception ex) { StatusMessage = ex.Message; }
            OnPropertyChanged(); _ = SaveSettingsAsync();
        }
    }
    public bool NotificationsEnabled
    {
        get => _settings.NotificationsEnabled;
        set
        {
            if (_settings.NotificationsEnabled == value) return;
            _settings.NotificationsEnabled = value;
            OnPropertyChanged();
            _ = SaveSettingsAsync();
        }
    }
    public bool AutoDownload
    {
        get => _settings.AutoDownload;
        set
        {
            if (_settings.AutoDownload == value) return;
            _settings.AutoDownload = value;
            OnPropertyChanged();
            _ = SaveSettingsAsync();
        }
    }
    public bool DeleteAfterDownload
    {
        get => _settings.DeleteAfterDownload;
        set
        {
            if (_settings.DeleteAfterDownload == value) return;
            _settings.DeleteAfterDownload = value;
            OnPropertyChanged();
            _ = SaveSettingsAsync();
        }
    }

    public async Task InitializeAsync()
    {
        ReloadFiles();
        ConnectionStatus = "Connecting...";
        try
        {
            await _apiService.ConnectAsync(DeviceId, ComputerName);
            IsConnected = true;
            ConnectionStatus = "Connected";
            StatusMessage = "Connected to the local MS Transfer Server.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException)
        {
            IsConnected = false;
            ConnectionStatus = "Not Connected";
            StatusMessage = $"Server connection failed: {ex.Message}";
        }
    }

    public void OpenReceivedFolder() => OpenPath(_settings.SaveFolder);

    private async Task OpenPairingWindowAsync()
    {
        try
        {
            var pairing = await _pairingService.CreatePairingAsync();
            var window = new PairingWindow(_settings.DeviceId, pairing.PairingUri, pairing.ExpiresAt);
            window.Owner = System.Windows.Application.Current.MainWindow;
            window.ShowDialog();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException)
        {
            IsConnected = false;
            ConnectionStatus = "Not Connected";
            StatusMessage = $"Pairing failed: {ex.Message}";
            System.Windows.MessageBox.Show(StatusMessage, "MS Receiver", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ChangeFolder()
    {
        using var dialog = new Forms.FolderBrowserDialog { InitialDirectory = _settings.SaveFolder };
        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
        _settings.SaveFolder = dialog.SelectedPath;
        Directory.CreateDirectory(_settings.SaveFolder);
        OnPropertyChanged(nameof(SaveFolder));
        ReloadFiles();
        _ = SaveSettingsAsync();
    }

    private async Task SimulateIncomingFileAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Simulate Incoming File",
            Filter = "Supported files|*.jpg;*.jpeg;*.png;*.pdf|Images|*.jpg;*.jpeg;*.png|PDF documents|*.pdf",
            Multiselect = false
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var received = await _receiver.ReceiveLocalFileAsync(dialog.FileName, _settings.SaveFolder);
            ReceivedFiles.Insert(0, received);
            OnPropertyChanged(nameof(HasNoFiles));
            StatusMessage = "File received successfully.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            StatusMessage = ex.Message;
            System.Windows.MessageBox.Show(ex.Message, "MS Receiver", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ReloadFiles()
    {
        ReceivedFiles.Clear();
        foreach (var file in _receiver.LoadReceivedFiles(_settings.SaveFolder)) ReceivedFiles.Add(file);
        OnPropertyChanged(nameof(HasNoFiles));
    }

    private void OpenSelectedFile()
    {
        if (SelectedFile is not null) OpenPath(SelectedFile.FullPath);
    }

    private void DeleteSelectedFromList()
    {
        if (SelectedFile is null) return;
        ReceivedFiles.Remove(SelectedFile);
        SelectedFile = null;
        OnPropertyChanged(nameof(HasNoFiles));
    }

    private static void OpenPath(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    private async Task SaveSettingsAsync()
    {
        try { await _settingsService.SaveAsync(_settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusMessage = ex.Message; }
    }
}
