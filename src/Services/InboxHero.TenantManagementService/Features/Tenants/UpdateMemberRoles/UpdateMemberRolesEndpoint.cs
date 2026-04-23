namespace InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;

public sealed record UpdateMemberRolesRequest(string[] Roles);

public sealed class UpdateMemberRolesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("/tenants/{tenantId:guid}/members/{userId}/roles",
            async (Guid tenantId, string userId, [FromBody] UpdateMemberRolesRequest request, ISender sender, ITenantContext tenantContext, CancellationToken ct) =>
                await HandleAsync(tenantId, userId, request, sender, tenantContext, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithTags("Tenants")
            .WithName(nameof(UpdateMemberRolesEndpoint))
            .WithSummary("Update member roles")
            .WithDescription("Updates the roles assigned to a tenant member");
    }

    private static async Task<IResult> HandleAsync(
        Guid tenantId,
        string userId,
        UpdateMemberRolesRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken ct)
    {
        // Validate route tenantId matches active tenant context
        if (tenantId != tenantContext.TenantId)
        {
            return TypedResults.Forbid();
        }

        var command = new UpdateMemberRolesCommand(tenantId, userId, request.Roles);
        await sender.Send(command, ct);
        return TypedResults.NoContent();
    }
}
