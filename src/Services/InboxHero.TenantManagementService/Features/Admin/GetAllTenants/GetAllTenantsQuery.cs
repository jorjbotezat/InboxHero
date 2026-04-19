namespace InboxHero.TenantManagementService.Features.Admin.GetAllTenants;

public sealed record GetAllTenantsQuery : IRequest<IReadOnlyList<TenantSummary>>;

public sealed record TenantSummary(Guid TenantId, int MemberCount);

public sealed class GetAllTenantsHandler(
    TenantManagementDbContext db,
    ILogger<GetAllTenantsHandler> logger) : IRequestHandler<GetAllTenantsQuery, IReadOnlyList<TenantSummary>>
{
    public async Task<IReadOnlyList<TenantSummary>> Handle(GetAllTenantsQuery request, CancellationToken ct)
    {
        var rows = await db.TenantMemberships
            .GroupBy(m => m.TenantId)
            .Select(g => new { TenantId = g.Key, MemberCount = g.Count() })
            .OrderByDescending(r => r.MemberCount)
            .ToListAsync(ct);

        var tenants = rows.Select(r => new TenantSummary(r.TenantId, r.MemberCount)).ToList();

        logger.LogInformation("Retrieved {Count} tenants for platform admin", tenants.Count);

        return tenants;
    }
}
