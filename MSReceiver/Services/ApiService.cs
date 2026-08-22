using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MSReceiver.Interfaces;

namespace MSReceiver.Services;

public sealed class ApiService : IApiService, IDisposable
{
    private const string ReceiverTokenKey = "receiver-token";
    private readonly HttpClient _client;
    private readonly ITokenStorage _tokenStorage;

    public ApiService(ITokenStorage tokenStorage, string baseUrl = "http://127.0.0.1:5098")
    {
        var uri = new Uri(baseUrl.TrimEnd('/') + "/");
        if (uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback)
            throw new InvalidOperationException("The MS Transfer API requires HTTPS except on localhost.");
        _tokenStorage = tokenStorage;
        _client = new HttpClient { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(10) };
    }

    public async Task ConnectAsync(string deviceId, string computerName, CancellationToken cancellationToken = default)
    {
        using var health = await _client.GetAsync("health", cancellationToken);
        health.EnsureSuccessStatusCode();

        var storedToken = await _tokenStorage.GetAsync(ReceiverTokenKey, cancellationToken);
        if (!string.IsNullOrWhiteSpace(storedToken))
        {
            SetBearer(storedToken);
            using var verification = await _client.GetAsync("api/v1/files", cancellationToken);
            if (verification.IsSuccessStatusCode) return;
            if (verification.StatusCode != HttpStatusCode.Unauthorized) verification.EnsureSuccessStatusCode();
            await _tokenStorage.DeleteAsync(ReceiverTokenKey, cancellationToken);
            _client.DefaultRequestHeaders.Authorization = null;
        }

        using var response = await _client.PostAsJsonAsync("api/v1/devices/register",
            new RegisterDeviceRequest(deviceId, computerName), cancellationToken);
        if (response.StatusCode == HttpStatusCode.Conflict)
            throw new InvalidOperationException("This device is registered but its local token is missing. Reset the server database or restore the token.");
        response.EnsureSuccessStatusCode();
        var registration = await response.Content.ReadFromJsonAsync<RegisterDeviceResponse>(cancellationToken)
                           ?? throw new InvalidDataException("The server returned an invalid registration response.");
        await _tokenStorage.SaveAsync(ReceiverTokenKey, registration.ReceiverToken, cancellationToken);
        SetBearer(registration.ReceiverToken);
    }

    public async Task<PairingSession> CreatePairingAsync(CancellationToken cancellationToken = default)
    {
        EnsureConnected();
        using var response = await _client.PostAsync("api/v1/pairings", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        var pairing = await response.Content.ReadFromJsonAsync<CreatePairingResponse>(cancellationToken)
                      ?? throw new InvalidDataException("The server returned an invalid pairing response.");
        return new PairingSession(pairing.PairingId, pairing.PairingUri, pairing.ExpiresAt);
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        _client.DefaultRequestHeaders.Authorization = null;
        return Task.CompletedTask;
    }

    private void SetBearer(string token) =>
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private void EnsureConnected()
    {
        if (_client.DefaultRequestHeaders.Authorization is null)
            throw new InvalidOperationException("MS Receiver is not connected to the server.");
    }

    public void Dispose() => _client.Dispose();

    private sealed record RegisterDeviceRequest(string DeviceId, string ComputerName);
    private sealed record RegisterDeviceResponse(string DeviceId, string ReceiverToken);
    private sealed record CreatePairingResponse(Guid PairingId, string PairingToken, string PairingUri, DateTimeOffset ExpiresAt);
}
