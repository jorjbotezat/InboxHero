namespace InboxHero.TenantManagementService.Infrastructure;

/// <summary>
/// Database-backed, cross-instance coordination for a membership operation and its tenant aggregate.
/// Acquisitions preserve per-membership ordering and then serialize all membership mutations for the tenant.
/// </summary>
public interface ITenantMembershipOperationLock
{
    Task<IAsyncDisposable> AcquireAsync(Guid tenantId, string userId, CancellationToken ct);
}
