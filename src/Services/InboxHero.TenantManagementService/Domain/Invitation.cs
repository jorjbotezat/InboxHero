using InboxHero.Shared.Kernel.SeedWork;
using InboxHero.TenantManagementService.Domain.Events;

namespace InboxHero.TenantManagementService.Domain;

/// <summary>
/// Invitation entity for inviting users to tenants.
/// Expiry is determined by <see cref="ExpiresAt"/>.
/// The <see cref="Token"/> property stores a SHA256 hash of the raw token, not the plaintext.
/// </summary>
public sealed class Invitation : Entity, IAggregateRoot
{
    public EmailAddress InviteeEmail { get; init; } = null!;
    public string[] Roles { get; init; } = [];
    
    /// <summary>
    /// SHA256 hash of the invitation token (hex-encoded).
    /// Never stores the raw token — hash is used for secure lookup.
    /// </summary>
    public string Token { get; init; } = string.Empty;
    
    public DateTime ExpiresAt { get; init; }
    public DateTime? ConsumedAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
    public bool IsConsumed => ConsumedAt.HasValue;
    public bool IsRevoked => RevokedAt.HasValue;
    public bool IsValid => !IsExpired && !IsConsumed && !IsRevoked;

    public void Accept()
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

        ConsumedAt = DateTime.UtcNow;
        AddDomainEvent(new InvitationAcceptedDomainEvent(Id, TenantId, InviteeEmail.Value));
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
        AddDomainEvent(new InvitationRevokedDomainEvent(Id, TenantId));
    }
}
