namespace InboxHero.TenantManagementService.Domain;

/// <summary>
/// Invitation entity for inviting users to tenants.
/// Expiry is determined by <see cref="ExpiresAt"/>.
/// The <see cref="Token"/> property stores a SHA256 hash of the raw token, not the plaintext.
/// </summary>
public sealed class Invitation
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid TenantId { get; init; }
    public string InviteeEmail { get; init; } = string.Empty;
    public string[] Roles { get; init; } = [];
    
    /// <summary>
    /// SHA256 hash of the invitation token (hex-encoded).
    /// Never stores the raw token — hash is used for secure lookup.
    /// </summary>
    public string Token { get; init; } = string.Empty;
    
    public DateTime ExpiresAt { get; init; }
    public DateTime? ConsumedAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }
    
    /// <summary>
    /// Timestamp when the Keycloak authentication step was completed (password setup or sign-in).
    /// Set when the frontend calls accept with complete=true after Keycloak redirect.
    /// </summary>
    public DateTime? KeycloakCompletedAt { get; private set; }
    
    /// <summary>
    /// Timestamp when hosted password setup was initiated for a new user.
    /// Set by StartHostedPasswordSetup. Indicates the invitation is in new-user flow.
    /// If null, the invitation is for an existing user and requires authenticated sign-in.
    /// </summary>
    public DateTime? PasswordSetupStartedAt { get; private set; }
    public string? HostedSetupCompletionTokenHash { get; private set; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
    public bool IsConsumed => ConsumedAt.HasValue;
    public bool IsRevoked => RevokedAt.HasValue;
    public bool IsValid => !IsExpired && !IsConsumed && !IsRevoked;

    public void EnsureCanBeAccepted()
    {
        if (IsConsumed)
        {
            throw new ConflictException("Invitation has already been accepted.");
        }

        if (IsRevoked)
        {
            throw new BadRequestException("Invitation has been revoked.");
        }

        if (IsExpired)
        {
            throw new BadRequestException("Invitation has expired.");
        }
    }

    public void MarkKeycloakCompleted()
    {
        EnsureCanBeAccepted();
        KeycloakCompletedAt = DateTime.UtcNow;
    }
    
    public void MarkPasswordSetupStarted(string hostedSetupCompletionTokenHash)
    {
        EnsureCanBeAccepted();
        HostedSetupCompletionTokenHash = hostedSetupCompletionTokenHash;
        PasswordSetupStartedAt = DateTime.UtcNow;
    }

    public void ResetPasswordSetupStarted()
    {
        HostedSetupCompletionTokenHash = null;
        PasswordSetupStartedAt = null;
    }

    public void Accept()
    {
        EnsureCanBeAccepted();
        ConsumedAt = DateTime.UtcNow;
    }

    public void Revoke()
    {
        if (IsConsumed)
        {
            throw new ConflictException("Invitation has already been accepted and cannot be revoked.");
        }

        if (IsRevoked)
        {
            throw new ConflictException("Invitation has already been revoked.");
        }

        RevokedAt = DateTime.UtcNow;
    }
}
