namespace InboxHero.EmailSendingService.Infrastructure;

/// <summary>
/// Computes HMAC-SHA256 signatures for tracking URLs embedded in outgoing emails.
/// Uses the same algorithm and config key as <c>AnalyticsService.TrackingUrlSigner</c>
/// so signatures are accepted by the AnalyticsService tracking endpoints.
/// Configure the shared secret via <c>Analytics:TrackingSignatureSecret</c>.
/// </summary>
public sealed class TrackingUrlSigner
{
    public const string ConfigurationKey = "Analytics:TrackingSignatureSecret";

    private readonly byte[] _keyBytes;

    public TrackingUrlSigner(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var secret = configuration[ConfigurationKey];
        _keyBytes = string.IsNullOrWhiteSpace(secret)
            ? []
            : Encoding.UTF8.GetBytes(secret);

        // Fail fast in non-development: tracking signatures computed with an empty key
        // will be rejected by AnalyticsService endpoints, silently breaking open/click tracking.
        if (!IsConfigured && !environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                $"{ConfigurationKey} must be configured in non-development environments. " +
                "This secret is shared with AnalyticsService and must match exactly.");
        }
    }

    public bool IsConfigured => _keyBytes.Length > 0;

    // Click payload: linkId:campaignId:contactId
    public string ComputeClickSignature(Guid linkId, Guid campaignId, Guid contactId)
        => Compute($"{linkId}:{campaignId}:{contactId}");

    // Open payload: campaignId:contactId
    public string ComputeOpenSignature(Guid campaignId, Guid contactId)
        => Compute($"{campaignId}:{contactId}");

    private string Compute(string payload)
    {
        var hash = HMACSHA256.HashData(_keyBytes, Encoding.UTF8.GetBytes(payload));
        return Base64UrlEncode(hash);
    }

    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
