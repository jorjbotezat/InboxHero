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

    [ActivatorUtilitiesConstructor]
    public ExportDownloadSigner(
        IConfiguration configuration,
        IHostEnvironment? environment = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var keyMaterial = ResolveKeyMaterial(configuration[ConfigurationKey], environment);
        _keyBytes = Encoding.UTF8.GetBytes(keyMaterial);
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public ExportDownloadSigner(IConfiguration configuration, TimeProvider? timeProvider)
        : this(configuration, environment: null, timeProvider: timeProvider)
    {
    }

    public (long ExpiresUnix, string Signature) Sign(
        string area,
        Guid tenantId,
        Guid jobId,
        string fileName,
        TimeSpan? ttl = null)
    {
        var normalizedArea = ValidateInputs(area, tenantId, jobId, fileName);

        var effectiveTtl = ttl ?? DefaultTtl;
        if (effectiveTtl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl), "TTL must be greater than zero.");
        }

        var expiresUnix = _timeProvider.GetUtcNow().Add(effectiveTtl).ToUnixTimeSeconds();
        var signature = ComputeSignature(normalizedArea, tenantId, jobId, fileName, expiresUnix);
        return (expiresUnix, signature);
    }

    public string BuildDownloadUrl(
        string area,
        Guid tenantId,
        Guid jobId,
        string fileName,
        TimeSpan? ttl = null)
    {
        var (expiresUnix, signature) = Sign(area, tenantId, jobId, fileName, ttl);
        var normalizedArea = area.Trim().Trim('/').ToLowerInvariant();
        var escapedFileName = Uri.EscapeDataString(fileName);
        return $"/api/exports/{normalizedArea}/{jobId}/download?tenantId={tenantId}&fileName={escapedFileName}&expires={expiresUnix}&sig={signature}";
    }

    public bool Verify(
        string area,
        Guid tenantId,
        Guid jobId,
        string fileName,
        long expiresUnix,
        string? signature)
    {
        if (string.IsNullOrWhiteSpace(area) || tenantId == Guid.Empty || jobId == Guid.Empty || string.IsNullOrWhiteSpace(fileName))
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

        var normalizedArea = area.Trim().Trim('/').ToLowerInvariant();
        var expected = ComputeSignature(normalizedArea, tenantId, jobId, fileName, expiresUnix);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes = Encoding.UTF8.GetBytes(signature);

        return CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    private string ComputeSignature(string normalizedArea, Guid tenantId, Guid jobId, string fileName, long expiresUnix)
    {
        var payload = $"{tenantId:N}|{normalizedArea}|{jobId:N}|{fileName}|{expiresUnix}";
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var hash = HMACSHA256.HashData(_keyBytes, payloadBytes);
        return Base64Url.EncodeToString(hash);
    }

    private static string ResolveKeyMaterial(string? configured, IHostEnvironment? environment)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        if (environment?.IsDevelopment() == true)
        {
            return DevFallbackSeed;
        }

        throw new InvalidOperationException(
            $"{ConfigurationKey} must be configured in non-development environments. " +
            "Set this secret to enable HMAC-signed export download URLs.");
    }

    private static string ValidateInputs(string area, Guid tenantId, Guid jobId, string fileName)
    {
        if (string.IsNullOrWhiteSpace(area))
        {
            throw new ArgumentException("Area cannot be empty.", nameof(area));
        }

        var normalizedArea = area.Trim().Trim('/').ToLowerInvariant();
        if (normalizedArea.Length == 0 || normalizedArea.Contains('/') || normalizedArea.Contains('\\'))
        {
            throw new ArgumentException("Area must be a single path segment.", nameof(area));
        }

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

        return normalizedArea;
    }
}
