namespace MSTransfer.Server.Configuration;

public sealed class ServerOptions
{
    public const string SectionName = "Server";
    public string DatabasePath { get; set; } = "App_Data/ms-transfer.db";
    public string StoragePath { get; set; } = "App_Data/files";
    public string PublicBaseUrl { get; set; } = "https://localhost:7048";
    public int PairingLifetimeMinutes { get; set; } = 5;
    public int SenderTokenLifetimeDays { get; set; } = 365;
    public long MaximumFileSizeBytes { get; set; } = 250L * 1024 * 1024;
}

