namespace InboxHero.Shared.Security;

/// <summary>
/// Computes and verifies HMAC-SHA256 signatures for tracking URLs to prevent forged analytics events.
/// Configure the shared secret via <c>Analytics:TrackingSignatureSecret</c> in app settings.
/// Also exposes the IP hash key (<c>Analytics:IpHashSecret</c>) for privacy-preserving IP hashing.
/// </summary>
public sealed class TrackingUrlSigner
{
    public const string ConfigurationKey = "Analytics:TrackingSignatureSecret";
    public const string IpHashConfigurationKey = "Analytics:IpHashSecret";

    private readonly byte[] _keyBytes;

    public byte[]? IpHashKey { get; }

    public TrackingUrlSigner(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var secret = configuration[ConfigurationKey];
        _keyBytes = string.IsNullOrWhiteSpace(secret)
            ? []
            : Encoding.UTF8.GetBytes(secret);

        // Fail fast in non-development so a misconfigured deployment is caught at startup
        // rather than silently accepting forged tracking events or breaking click/open tracking.
        if (!IsConfigured && !environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                $"{ConfigurationKey} must be configured in non-development environments. " +
                "Set this secret to enable HMAC-signed tracking URLs.");
        }

        var ipHashSecret = configuration[IpHashConfigurationKey];
        IpHashKey = string.IsNullOrWhiteSpace(ipHashSecret)
            ? null
            : Encoding.UTF8.GetBytes(ipHashSecret);
    }

    public bool IsConfigured => _keyBytes.Length > 0;

    /// <summary>Computes a URL-safe Base64 HMAC-SHA256 signature over the payload.</summary>
    public string Compute(string payload)
    {
        var hash = HMACSHA256.HashData(_keyBytes, Encoding.UTF8.GetBytes(payload));
        return Base64Url.EncodeToString(hash);
    }

    /// <summary>Returns true when <paramref name="signature"/> matches the expected HMAC for <paramref name="payload"/>.</summary>
    public bool Verify(string payload, string signature)
    {
        if (!IsConfigured || string.IsNullOrEmpty(signature))
        {
            return false;
        }

        var expected = Compute(payload);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(signature));
    }

    public string ComputeClickSignature(Guid linkId, Guid campaignId, Guid contactId)
        => Compute($"{linkId}:{campaignId}:{contactId}");

    public bool VerifyClickSignature(Guid linkId, Guid campaignId, Guid contactId, string signature)
        => Verify($"{linkId}:{campaignId}:{contactId}", signature);

    public string ComputeOpenSignature(Guid campaignId, Guid contactId)
        => Compute($"{campaignId}:{contactId}");

    public bool VerifyOpenSignature(Guid campaignId, Guid contactId, string signature)
        => Verify($"{campaignId}:{contactId}", signature);
}
