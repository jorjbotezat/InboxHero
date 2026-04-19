namespace InboxHero.TenantManagementService.Features.Admin.GetAllTenants;

public sealed record GetAllTenantsQuery : IRequest<IReadOnlyList<TenantSummary>>;

public sealed record TenantSummary(Guid TenantId, string Name, int MemberCount);

public sealed class GetAllTenantsHandler(
    TenantManagementDbContext db,
    ILogger<GetAllTenantsHandler> logger) : IRequestHandler<GetAllTenantsQuery, IReadOnlyList<TenantSummary>>
{
    public async Task<IReadOnlyList<TenantSummary>> Handle(GetAllTenantsQuery request, CancellationToken ct)
    {
        var rows = await db.TenantMemberships
            .GroupBy(m => m.TenantId)
            .Select(g => new { TenantId = g.Key, Name = g.Min(m => m.Name), MemberCount = g.Count() })
            .OrderByDescending(r => r.MemberCount)
            .ToListAsync(ct);

        var tenants = rows.Select(r => new TenantSummary(r.TenantId, r.Name ?? string.Empty, r.MemberCount)).ToList();

        logger.LogInformation("Retrieved {Count} tenants for platform admin", tenants.Count);

        return tenants;
    }
}
