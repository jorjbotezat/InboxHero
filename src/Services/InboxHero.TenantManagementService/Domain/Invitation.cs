namespace InboxHero.TenantManagementService.Domain;

/// <summary>
/// Invitation entity for inviting users to tenants.
/// Expiry is determined by <see cref="ExpiresAt"/>.
/// The <see cref="Token"/> property stores a SHA256 hash of the raw token, not the plaintext.
/// </summary>
public sealed class Invitation : AuditableEntity, IAggregateRoot
{
    private static readonly HashSet<string> AllowedTenantRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        InboxHeroRoles.TenantOwner,
        InboxHeroRoles.CampaignManager,
        InboxHeroRoles.TemplateDesigner,
        InboxHeroRoles.ContactManager,
        InboxHeroRoles.Analyst
    };

    private readonly string[] _roles = [];

    public string InviteeEmail { get; private init; } = string.Empty;

    public IReadOnlyCollection<string> Roles
    {
        get => _roles;
        private init => _roles = value?.Distinct(StringComparer.OrdinalIgnoreCase).ToArray() ?? [];
    }
    
    /// <summary>
    /// SHA256 hash of the invitation token (hex-encoded).
    /// Never stores the raw token — hash is used for secure lookup.
    /// </summary>
    public string Token { get; private init; } = string.Empty;
    
    public DateTime ExpiresAt { get; private init; }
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

    /// <summary>EF Core parameterless constructor.</summary>
    private Invitation() { }

    public static Invitation Create(Guid tenantId, string inviteeEmail, IReadOnlyCollection<string> roles, string tokenHash, DateTime expiresAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inviteeEmail);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        if (roles is null || roles.Count == 0)
        {
            throw new BadRequestException("Roles must not be null or empty. Provide at least one role.");
        }

        var distinctRoles = roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var invalidRoles = distinctRoles.Where(r => !AllowedTenantRoles.Contains(r)).ToArray();
        if (invalidRoles.Length > 0)
        {
            throw new BadRequestException($"Invalid roles: {string.Join(", ", invalidRoles)}. Allowed roles are: {string.Join(", ", AllowedTenantRoles.OrderBy(role => role, StringComparer.Ordinal))}");
        }

        return new Invitation
        {
            TenantId = tenantId,
            InviteeEmail = inviteeEmail,
            Roles = distinctRoles,
            Token = tokenHash,
            ExpiresAt = expiresAt
        };
    }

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
