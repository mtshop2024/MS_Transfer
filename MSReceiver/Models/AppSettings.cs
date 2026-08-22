namespace MSReceiver.Models;

public sealed class AppSettings
{
    public string DeviceId { get; set; } = string.Empty;
    public string SaveFolder { get; set; } = string.Empty;
    public bool StartWithWindows { get; set; }
    public bool NotificationsEnabled { get; set; } = true;
    public bool AutoDownload { get; set; } = true;
    public bool DeleteAfterDownload { get; set; }
}

