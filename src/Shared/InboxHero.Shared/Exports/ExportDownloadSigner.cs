using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace InboxHero.Shared.Exports;

/// <summary>
/// Signs and verifies time-limited HMAC-SHA256 export download tokens using constant-time comparison.
/// </summary>
public sealed class ExportDownloadSigner
{
    public const string ConfigurationKey = "Exports:SigningSecret";
    public static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(15);

    private const string DevFallbackSeed = "inboxhero-local-dev-export-signing-material";

    private readonly byte[] _keyBytes;
    private readonly TimeProvider _timeProvider;

    public ExportDownloadSigner(IConfiguration configuration, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var configured = configuration[ConfigurationKey];
        var keyMaterial = string.IsNullOrWhiteSpace(configured) ? DevFallbackSeed : configured;
        _keyBytes = Encoding.UTF8.GetBytes(keyMaterial);
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public (long ExpiresUnix, string Signature) Sign(
        Guid tenantId,
        Guid jobId,
        string fileName,
        TimeSpan? ttl = null)
    {
        ValidateInputs(tenantId, jobId, fileName);

        var effectiveTtl = ttl ?? DefaultTtl;
        if (effectiveTtl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl), "TTL must be greater than zero.");
        }

        var expiresUnix = _timeProvider.GetUtcNow().Add(effectiveTtl).ToUnixTimeSeconds();
        var signature = ComputeSignature(tenantId, jobId, fileName, expiresUnix);
        return (expiresUnix, signature);
    }

    public string BuildQueryString(
        Guid tenantId,
        Guid jobId,
        string fileName,
        TimeSpan? ttl = null)
    {
        var (expiresUnix, signature) = Sign(tenantId, jobId, fileName, ttl);
        return $"expires={expiresUnix}&sig={signature}";
    }

    public bool Verify(
        Guid tenantId,
        Guid jobId,
        string fileName,
        long expiresUnix,
        string? signature)
    {
        if (tenantId == Guid.Empty || jobId == Guid.Empty || string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        if (expiresUnix < _timeProvider.GetUtcNow().ToUnixTimeSeconds())
        {
            return false;
        }

        var expected = ComputeSignature(tenantId, jobId, fileName, expiresUnix);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes = Encoding.UTF8.GetBytes(signature);

        return CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    private string ComputeSignature(Guid tenantId, Guid jobId, string fileName, long expiresUnix)
    {
        var payload = $"{tenantId:N}|{jobId:N}|{fileName}|{expiresUnix}";
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var hash = HMACSHA256.HashData(_keyBytes, payloadBytes);
        return Base64Url.EncodeToString(hash);
    }

    private static void ValidateInputs(Guid tenantId, Guid jobId, string fileName)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        if (jobId == Guid.Empty)
        {
            throw new ArgumentException("JobId cannot be empty.", nameof(jobId));
        }

        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("FileName cannot be empty.", nameof(fileName));
        }
    }
}
