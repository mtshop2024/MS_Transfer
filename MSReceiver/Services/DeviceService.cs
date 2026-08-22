using System.Security.Cryptography;

namespace MSReceiver.Services;

public sealed class DeviceService
{
    public string ComputerName => Environment.MachineName;

    public static string GenerateDeviceId()
    {
        Span<byte> bytes = stackalloc byte[6];
        RandomNumberGenerator.Fill(bytes);
        return $"MSR-{Convert.ToHexString(bytes)}";
    }
}

