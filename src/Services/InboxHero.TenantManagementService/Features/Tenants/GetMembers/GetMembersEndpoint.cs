namespace InboxHero.TenantManagementService.Features.Tenants.GetMembers;

public sealed class GetMembersEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/tenants/{tenantId:guid}/members",
            async (Guid tenantId, ISender sender, ITenantContext tenantContext, CancellationToken ct) =>
                await HandleAsync(tenantId, sender, tenantContext, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces<IReadOnlyList<TenantMemberResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithTags("Tenants")
            .WithName(nameof(GetMembersEndpoint))
            .WithSummary("Get tenant members")
            .WithDescription("Returns all members of a tenant with their roles");
    }

    private static async Task<IResult> HandleAsync(
        Guid tenantId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken ct)
    {
        // Validate route tenantId matches active tenant context
        if (tenantId != tenantContext.TenantId)
        {
            return TypedResults.Forbid();
        }

        var query = new GetMembersQuery(tenantId);
        var members = await sender.Send(query, ct);
        return TypedResults.Ok(members);
    }
}

public sealed record TenantMemberResponse(
    Guid Id,
    Guid TenantId,
    string UserId,
    string UserEmail,
    string[] Roles);
