namespace InboxHero.TenantManagementService.Features.Tenants.GetMembers;

public sealed class GetMembersEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/tenants/{tenantId:guid}/members",
            async (Guid tenantId, ISender sender, ITenantContext tenantContext, CancellationToken ct) =>
                await HandleAsync(tenantId, sender, tenantContext, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces<GetMembersResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithTags("Tenants")
            .WithName(nameof(GetMembersEndpoint))
            .WithSummary("Get tenant members")
            .WithDescription("Returns all active members and pending/expired invitations for a tenant");
    }

    private static async Task<IResult> HandleAsync(
        Guid tenantId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken ct)
    {
        var isPlatformAdmin = tenantContext.Roles.Contains(InboxHeroRoles.PlatformAdmin);
        if (tenantId != tenantContext.TenantId && !isPlatformAdmin)
        {
            return TypedResults.Forbid();
        }

        var query = new GetMembersQuery(tenantId);
        var response = await sender.Send(query, ct);
        return TypedResults.Ok(response);
    }
}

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
