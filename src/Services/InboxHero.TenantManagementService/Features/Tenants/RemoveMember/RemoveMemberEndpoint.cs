using InboxHero.Shared.Auth;
using InboxHero.Shared.Endpoints;
using MediatR;

namespace InboxHero.TenantManagementService.Features.Tenants.RemoveMember;

public sealed class RemoveMemberEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete("/tenants/{tenantId:guid}/members/{userId}",
            async (Guid tenantId, string userId, ISender sender, CancellationToken ct) =>
                await HandleAsync(tenantId, userId, sender, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Tenants")
            .WithName(nameof(RemoveMemberEndpoint))
            .WithSummary("Remove a member from a tenant")
            .WithDescription("Removes a user's membership from a tenant");
    }

    private static async Task<NoContent> HandleAsync(
        Guid tenantId,
        string userId,
        ISender sender,
        CancellationToken ct)
    {
        var command = new RemoveMemberCommand(tenantId, userId);
        await sender.Send(command, ct);
        return TypedResults.NoContent();
    }
}
