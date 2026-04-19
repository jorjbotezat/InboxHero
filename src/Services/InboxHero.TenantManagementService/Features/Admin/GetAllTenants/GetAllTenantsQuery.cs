namespace InboxHero.TenantManagementService.Features.Admin.GetAllTenants;

public sealed record GetAllTenantsQuery : IRequest<IReadOnlyList<TenantSummary>>;

public sealed record TenantSummary(Guid TenantId, int MemberCount);

public sealed class GetAllTenantsHandler(
    TenantManagementDbContext db,
    ILogger<GetAllTenantsHandler> logger) : IRequestHandler<GetAllTenantsQuery, IReadOnlyList<TenantSummary>>
{
    public async Task<IReadOnlyList<TenantSummary>> Handle(GetAllTenantsQuery request, CancellationToken ct)
    {
        var tenants = await db.TenantMemberships
            .GroupBy(m => m.TenantId)
            .Select(g => new TenantSummary(g.Key, g.Count()))
            .OrderByDescending(t => t.MemberCount)
            .ToListAsync(ct);

        logger.LogInformation("Retrieved {Count} tenants for platform admin", tenants.Count);

        return tenants;
    }
}
