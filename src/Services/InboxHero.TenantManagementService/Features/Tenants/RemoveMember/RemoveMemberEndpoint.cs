namespace InboxHero.TenantManagementService.Features.Tenants.RemoveMember;

public sealed class RemoveMemberEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete("/tenants/{tenantId:guid}/members/{userId}",
            async (Guid tenantId, string userId, ISender sender, ITenantContext tenantContext, CancellationToken ct) =>
                await HandleAsync(tenantId, userId, sender, tenantContext, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Tenants")
            .WithName(nameof(RemoveMemberEndpoint))
            .WithSummary("Remove a member from a tenant")
            .WithDescription("Removes a user's membership from a tenant");
    }

    private static async Task<IResult> HandleAsync(
        Guid tenantId,
        string userId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken ct)
    {
        // Validate route tenantId matches active tenant context
        if (tenantId != tenantContext.TenantId)
        {
            return TypedResults.Forbid();
        }

        var command = new RemoveMemberCommand(tenantId, userId);
        await sender.Send(command, ct);
        return TypedResults.NoContent();
    }
}
