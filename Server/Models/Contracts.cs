namespace MSTransfer.Server.Models;

public sealed record RegisterDeviceRequest(string DeviceId, string ComputerName);
public sealed record RegisterDeviceResponse(string DeviceId, string ReceiverToken);
public sealed record CreatePairingResponse(Guid PairingId, string PairingToken, string PairingUri, DateTimeOffset ExpiresAt);
public sealed record ClaimPairingRequest(string? IphoneName);
public sealed record ClaimPairingResponse(string DeviceId, string SenderToken, DateTimeOffset ExpiresAt);
public sealed record PairingStatusResponse(Guid PairingId, string Status, DateTimeOffset ExpiresAt);
public sealed record FileItemResponse(Guid Id, string FileName, string ContentType, long Size, DateTimeOffset UploadedAt);

public sealed record DeviceRecord(string DeviceId, string ComputerName, string ReceiverTokenHash);
public sealed record PairingRecord(Guid Id, string DeviceId, string TokenHash, string Status, DateTimeOffset ExpiresAt);
public sealed record SenderRecord(string DeviceId, string TokenHash, DateTimeOffset ExpiresAt);
public sealed record StoredFileRecord(Guid Id, string DeviceId, string OriginalName, string InternalName,
    string ContentType, long Size, DateTimeOffset UploadedAt);

