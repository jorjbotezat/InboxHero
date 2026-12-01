namespace InboxHero.TenantManagementService.Infrastructure;

public interface IInvitationLookup
{
    Task<Invitation?> GetByTokenHashAsync(string tokenHash, CancellationToken ct = default);
    Task<Invitation?> GetByCompletionTokenHashAsync(string completionTokenHash, CancellationToken ct = default);
    Task<bool> HasActiveInvitationAsync(Guid tenantId, string email, CancellationToken ct = default);
    Task<IReadOnlyList<Invitation>> GetPendingAndExpiredByTenantIdAsync(Guid tenantId, CancellationToken ct = default);
}
