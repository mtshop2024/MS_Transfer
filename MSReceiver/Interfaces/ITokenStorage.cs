namespace MSReceiver.Interfaces;

public interface ITokenStorage
{
    Task SaveAsync(string key, string token, CancellationToken cancellationToken = default);
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);
}

