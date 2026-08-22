using System.Text.Json;
using MSReceiver.Models;

namespace MSReceiver.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MS Transfer", "MSReceiver", "settings.json");

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        AppSettings settings;
        try
        {
            if (File.Exists(_settingsPath))
            {
                await using var stream = File.OpenRead(_settingsPath);
                settings = await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions, cancellationToken)
                           ?? new AppSettings();
            }
            else settings = new AppSettings();
        }
        catch (JsonException)
        {
            settings = new AppSettings();
        }

        if (string.IsNullOrWhiteSpace(settings.DeviceId))
            settings.DeviceId = DeviceService.GenerateDeviceId();
        if (string.IsNullOrWhiteSpace(settings.SaveFolder))
            settings.SaveFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MS Receiver");

        Directory.CreateDirectory(settings.SaveFolder);
        await SaveAsync(settings, cancellationToken);
        return settings;
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(_settingsPath)!;
        Directory.CreateDirectory(directory);
        var temporaryPath = _settingsPath + ".tmp";
        await using (var stream = File.Create(temporaryPath))
            await JsonSerializer.SerializeAsync(stream, settings, JsonOptions, cancellationToken);
        File.Move(temporaryPath, _settingsPath, true);
    }
}

