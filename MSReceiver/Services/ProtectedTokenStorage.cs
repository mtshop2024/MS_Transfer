using System.Security.Cryptography;
using System.Text;
using MSReceiver.Interfaces;

namespace MSReceiver.Services;

public sealed class ProtectedTokenStorage : ITokenStorage
{
    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MS Transfer", "MSReceiver", "tokens");

    public async Task SaveAsync(string key, string token, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_folder);
        var protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser);
        await File.WriteAllBytesAsync(GetPath(key), protectedBytes, cancellationToken);
    }

    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = GetPath(key);
        if (!File.Exists(path)) return null;
        var protectedBytes = await File.ReadAllBytesAsync(path, cancellationToken);
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser));
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        File.Delete(GetPath(key));
        return Task.CompletedTask;
    }

    private string GetPath(string key)
    {
        var safeKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(_folder, safeKey + ".bin");
    }
}

