using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace InboxHero.TenantManagementService.Features.Tenants.GetMembers;

public sealed record GetMembersQuery(Guid TenantId) : IRequest<IReadOnlyList<TenantMemberResponse>>;

public sealed record TenantMemberResponse(
    Guid Id,
    Guid TenantId,
    string UserId,
    string UserEmail,
    string[] Roles);

public sealed class GetMembersHandler(
    TenantManagementDbContext db,
    ILogger<GetMembersHandler> logger) : IRequestHandler<GetMembersQuery, IReadOnlyList<TenantMemberResponse>>
{
    public async Task<IReadOnlyList<TenantMemberResponse>> Handle(GetMembersQuery request, CancellationToken ct)
    {
        var memberships = await db.TenantMemberships
            .Where(m => m.TenantId == request.TenantId)
            .Select(m => new TenantMemberResponse(
                m.Id,
                m.TenantId,
                m.UserId,
                m.UserEmail,
                m.Roles))
            .ToListAsync(ct);

        logger.LogInformation("Retrieved {Count} members for tenant {TenantId}",
            memberships.Count, request.TenantId);

        return memberships;
    }
}
