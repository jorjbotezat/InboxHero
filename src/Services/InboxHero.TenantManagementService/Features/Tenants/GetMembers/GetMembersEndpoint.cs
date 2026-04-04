using InboxHero.Shared.Auth;
using InboxHero.Shared.Endpoints;
using MediatR;

namespace InboxHero.TenantManagementService.Features.Tenants.GetMembers;

public sealed class GetMembersEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/tenants/{tenantId:guid}/members",
            async (Guid tenantId, ISender sender, CancellationToken ct) =>
                await HandleAsync(tenantId, sender, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces<IReadOnlyList<TenantMemberResponse>>(StatusCodes.Status200OK)
            .WithTags("Tenants")
            .WithName(nameof(GetMembersEndpoint))
            .WithSummary("Get tenant members")
            .WithDescription("Returns all members of a tenant with their roles");
    }

    private static async Task<Ok<IReadOnlyList<TenantMemberResponse>>> HandleAsync(
        Guid tenantId,
        ISender sender,
        CancellationToken ct)
    {
        var query = new GetMembersQuery(tenantId);
        var members = await sender.Send(query, ct);
        return TypedResults.Ok(members);
    }
}
