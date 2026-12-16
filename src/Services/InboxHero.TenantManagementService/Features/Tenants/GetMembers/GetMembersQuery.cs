namespace InboxHero.TenantManagementService.Features.Tenants.GetMembers;

public sealed record GetMembersQuery(Guid TenantId) : IRequest<GetMembersResponse>;

public sealed record GetMembersResponse(
    IReadOnlyList<TenantMemberResponse> Members,
    IReadOnlyList<TenantInvitationResponse> Invitations);

public sealed record TenantMemberResponse(
    Guid Id,
    Guid TenantId,
    string UserId,
    string UserEmail,
    string[] Roles);

public sealed record TenantInvitationResponse(
    Guid Id,
    Guid TenantId,
    string InviteeEmail,
    string[] Roles,
    DateTime ExpiresAt,
    string Status);

public sealed class GetMembersHandler(
    TenantManagementDbContext db,
    IInvitationLookup invitationLookup,
    ILogger<GetMembersHandler> logger) : IRequestHandler<GetMembersQuery, GetMembersResponse>
{
    public async Task<GetMembersResponse> Handle(GetMembersQuery request, CancellationToken cancellationToken)
    {
        var members = await db.TenantMemberships
            .AsNoTracking()
            .Where(m => m.TenantId == request.TenantId)
            .Select(m => new TenantMemberResponse(
                m.Id,
                m.TenantId,
                m.UserId,
                m.UserEmail,
                m.Roles))
            .ToListAsync(cancellationToken);

        var rawInvitations = await invitationLookup.GetPendingAndExpiredByTenantIdAsync(request.TenantId, cancellationToken);
        var invitations = rawInvitations
            .Select(i => new TenantInvitationResponse(
                i.Id,
                i.TenantId,
                i.InviteeEmail,
                i.Roles,
                i.ExpiresAt,
                i.IsExpired ? "Expired" : "Pending"))
            .ToList();

        logger.LogInformation("Retrieved {MemberCount} members and {InviteCount} invitations for tenant {TenantId}",
            members.Count, invitations.Count, request.TenantId);

        return new GetMembersResponse(members, invitations);
    }
}
