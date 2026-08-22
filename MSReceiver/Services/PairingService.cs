using MSReceiver.Interfaces;

namespace MSReceiver.Services;

public sealed class PairingService(IApiService apiService)
{
    public Task<PairingSession> CreatePairingAsync(CancellationToken cancellationToken = default) =>
        apiService.CreatePairingAsync(cancellationToken);
}
