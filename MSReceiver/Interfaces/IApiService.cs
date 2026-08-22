namespace MSReceiver.Interfaces;

public interface IApiService
{
    Task ConnectAsync(string deviceId, string computerName, CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);
    Task<PairingSession> CreatePairingAsync(CancellationToken cancellationToken = default);
}

public sealed record PairingSession(Guid PairingId, string PairingUri, DateTimeOffset ExpiresAt);
