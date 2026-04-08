namespace InboxHero.TenantManagementService.Domain;

/// <summary>
/// Invitation entity for inviting users to tenants.
/// Expiry is determined by <see cref="ExpiresAt"/>, while <see cref="CreatedAt"/> records when the invitation was created.
/// </summary>
public sealed class Invitation
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid TenantId { get; init; }
    public string InviteeEmail { get; init; } = string.Empty;
    public string[] Roles { get; init; } = [];
    public string Token { get; init; } = string.Empty;
    public DateTime ExpiresAt { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime? ConsumedAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }

    public bool IsExpired => DateTime.UtcNow > ExpiresAt;
    public bool IsConsumed => ConsumedAt.HasValue;
    public bool IsRevoked => RevokedAt.HasValue;
    public bool IsValid => !IsExpired && !IsConsumed && !IsRevoked;

    public void Accept()
    {
        if (IsConsumed) throw new ConflictException("Invitation has already been accepted.");
        if (IsRevoked) throw new BadRequestException("Invitation has been revoked.");
        if (IsExpired) throw new BadRequestException("Invitation has expired.");
        ConsumedAt = DateTime.UtcNow;
    }

    public void Revoke()
    {
        if (IsConsumed) throw new ConflictException("Invitation has already been accepted and cannot be revoked.");
        if (IsRevoked) throw new ConflictException("Invitation has already been revoked.");
        RevokedAt = DateTime.UtcNow;
    }
}
