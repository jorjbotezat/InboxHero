using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Configuration;

namespace InboxHero.EmailSendingService.Infrastructure;

/// <summary>
/// Computes HMAC-SHA256 signatures for tracking URLs embedded in outgoing emails.
/// Uses the same algorithm and config key as <c>AnalyticsService.TrackingUrlSigner</c>
/// so signatures are accepted by the AnalyticsService tracking endpoints.
/// Configure the shared secret via <c>Analytics:TrackingSignatureSecret</c>.
/// </summary>
public sealed class TrackingUrlSigner
{
    private readonly byte[] _keyBytes;

    public TrackingUrlSigner(IConfiguration configuration)
    {
        var secret = configuration["Analytics:TrackingSignatureSecret"];
        _keyBytes = string.IsNullOrWhiteSpace(secret)
            ? []
            : Encoding.UTF8.GetBytes(secret);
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
