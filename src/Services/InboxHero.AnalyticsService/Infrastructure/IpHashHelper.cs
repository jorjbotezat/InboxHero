using System.Security.Cryptography;
using System.Text;

namespace InboxHero.AnalyticsService.Infrastructure;

public static class IpHashHelper
{
    /// <summary>
    /// Computes an HMAC-SHA256 hash of the IP address using the provided <paramref name="key"/>.
    /// Falls back to unsalted SHA-256 if no key is configured (development mode).
    /// </summary>
    public static string? Compute(string? ip, byte[]? key = null)
    {
        if (string.IsNullOrWhiteSpace(ip))
        {
            return null;
        }

        var inputBytes = Encoding.UTF8.GetBytes(ip);

        byte[] hash = key is { Length: > 0 }
            ? HMACSHA256.HashData(key, inputBytes)
            : SHA256.HashData(inputBytes);

        return Convert.ToHexStringLower(hash);
    }
}
