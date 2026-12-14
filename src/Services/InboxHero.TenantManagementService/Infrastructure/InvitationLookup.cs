namespace InboxHero.TenantManagementService.Infrastructure;

public sealed class InvitationLookup(TenantManagementDbContext db) : IInvitationLookup
{
    public async Task<Invitation?> GetByTokenHashAsync(string tokenHash, CancellationToken ct = default)
    {
        return await db.Invitations
            .FirstOrDefaultAsync(i => i.Token == tokenHash, ct);
    }

    public async Task<Invitation?> GetByCompletionTokenHashAsync(string completionTokenHash, CancellationToken ct = default)
    {
        return await db.Invitations
            .FirstOrDefaultAsync(i => i.HostedSetupCompletionTokenHash == completionTokenHash, ct);
    }

    public async Task<bool> HasActiveInvitationAsync(Guid tenantId, string email, CancellationToken ct = default)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var now = DateTime.UtcNow;
        return await db.Invitations
            .AnyAsync(i => i.TenantId == tenantId &&
                           i.InviteeEmail == normalizedEmail &&
                           i.ConsumedAt == null &&
                           i.RevokedAt == null &&
                           i.ExpiresAt > now, ct);
    }

    public async Task<IReadOnlyList<Invitation>> GetPendingAndExpiredByTenantIdAsync(Guid tenantId, CancellationToken ct = default)
    {
        return await db.Invitations
            .AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.ConsumedAt == null && i.RevokedAt == null)
            .OrderByDescending(i => i.ExpiresAt)
            .ToListAsync(ct);
    }
}
