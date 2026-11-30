namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>
/// Cryptographic utilities for generating and hashing invitation and completion tokens.
/// Raw tokens are 32 random bytes Base64Url-encoded (safe for URLs).
/// Tokens are hashed using SHA-256 (hex-encoded) before storing in the database.
/// </summary>
public static class InvitationTokenHasher
{
    /// <summary>
    /// Generates a 32-byte cryptographically secure URL-safe token.
    /// </summary>
    public static string GenerateToken()
    {
        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        return Base64UrlTextEncoder.Encode(tokenBytes);
    }

    /// <summary>
    /// Computes the SHA-256 hex-encoded hash of the raw token.
    /// </summary>
    public static string HashToken(string rawToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawToken);
        var bytes = Encoding.UTF8.GetBytes(rawToken);
        var hashBytes = SHA256.HashData(bytes);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }
}
