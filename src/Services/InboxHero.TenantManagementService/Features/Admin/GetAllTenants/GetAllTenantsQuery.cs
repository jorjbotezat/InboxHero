namespace InboxHero.TenantManagementService.Features.Admin.GetAllTenants;

public sealed record GetAllTenantsQuery : IRequest<IReadOnlyList<TenantSummary>>;

public sealed record TenantSummary(Guid TenantId, string Name, int MemberCount);

public sealed class GetAllTenantsHandler(
    TenantManagementDbContext db,
    ILogger<GetAllTenantsHandler> logger) : IRequestHandler<GetAllTenantsQuery, IReadOnlyList<TenantSummary>>
{
    public async Task<IReadOnlyList<TenantSummary>> Handle(GetAllTenantsQuery request, CancellationToken cancellationToken)
    {
        var tenants = await db.Tenants
            .AsNoTracking()
            .OrderByDescending(t => t.Memberships.Count)
            .Select(t => new TenantSummary(t.Id, t.Name, t.Memberships.Count))
            .ToListAsync(cancellationToken);

        logger.LogInformation("Retrieved {Count} tenants for platform admin", tenants.Count);

        return tenants;
    }
}
