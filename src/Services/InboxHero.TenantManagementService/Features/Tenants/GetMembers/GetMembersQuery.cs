namespace InboxHero.TenantManagementService.Features.Tenants.GetMembers;

public sealed record GetMembersQuery(Guid TenantId) : IRequest<IReadOnlyList<TenantMemberResponse>>;

public sealed record TenantMemberResponse(
    Guid Id,
    Guid TenantId,
    string? UserId,
    string UserEmail,
    string[] Roles,
    TenantMemberStatus Status,
    DateTime? InvitationExpiresAt);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TenantMemberStatus
{
    Active,
    Pending
}

public sealed class GetMembersHandler(
    TenantManagementDbContext db,
    ILogger<GetMembersHandler> logger) : IRequestHandler<GetMembersQuery, IReadOnlyList<TenantMemberResponse>>
{
    public async Task<IReadOnlyList<TenantMemberResponse>> Handle(GetMembersQuery request, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var memberships = await db.TenantMemberships
            .AsNoTracking()
            .Where(m => m.TenantId == request.TenantId)
            .Select(m => new TenantMemberResponse(
                m.Id,
                m.TenantId,
                m.UserId,
                m.UserEmail,
                m.Roles,
                TenantMemberStatus.Active,
                null))
            .ToListAsync(ct);

        var pendingInvitations = await db.Invitations
            .AsNoTracking()
            .Where(i => i.TenantId == request.TenantId &&
                        i.ConsumedAt == null &&
                        i.RevokedAt == null &&
                        i.ExpiresAt > now)
            .Select(i => new TenantMemberResponse(
                i.Id,
                i.TenantId,
                null,
                i.InviteeEmail,
                i.Roles,
                TenantMemberStatus.Pending,
                i.ExpiresAt))
            .ToListAsync(ct);

        var members = memberships
            .Concat(pendingInvitations)
            .OrderBy(member => member.UserEmail)
            .ThenBy(member => member.Status)
            .ToArray();

        logger.LogInformation(
            "Retrieved {ActiveCount} active members and {PendingInvitationCount} pending invitations for tenant {TenantId}",
            memberships.Count, pendingInvitations.Count, request.TenantId);

        return members;
    }
}
