namespace MSReceiver.Models;

public sealed class ReceivedFile
{
    public required string FileName { get; init; }
    public required string FullPath { get; init; }
    public required string Type { get; init; }
    public long SizeBytes { get; init; }
    public DateTime ReceivedDate { get; init; }
    public string Status { get; init; } = "Received";
    public string DisplaySize => SizeBytes switch
    {
        >= 1_073_741_824 => $"{SizeBytes / 1_073_741_824d:0.##} GB",
        >= 1_048_576 => $"{SizeBytes / 1_048_576d:0.##} MB",
        >= 1024 => $"{SizeBytes / 1024d:0.##} KB",
        _ => $"{SizeBytes} B"
    };
}

