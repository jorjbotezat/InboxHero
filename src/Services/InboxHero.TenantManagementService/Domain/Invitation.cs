namespace InboxHero.TenantManagementService.Domain;

/// <summary>
/// Invitation entity for inviting users to tenants.
/// CreatedAt is required for expiry calculation (CreatedAt + 72h).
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
    public DateTime? ConsumedAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    public bool IsExpired => DateTime.UtcNow > ExpiresAt;
    public bool IsConsumed => ConsumedAt.HasValue;
    public bool IsRevoked => RevokedAt.HasValue;
    public bool IsValid => !IsExpired && !IsConsumed && !IsRevoked;
}
