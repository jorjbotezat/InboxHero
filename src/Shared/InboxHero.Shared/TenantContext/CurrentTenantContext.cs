using Microsoft.AspNetCore.Http;

namespace InboxHero.Shared.TenantContext;

/// <summary>
/// Scoped service that holds the current tenant ID extracted from HTTP headers
/// </summary>
public sealed class CurrentTenantContext : ITenantContext
{
    public Guid TenantId { get; private set; }

    public void SetTenantId(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId cannot be empty", nameof(tenantId));

        TenantId = tenantId;
    }
}
