namespace InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;

public sealed class UpdateMemberRolesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("/tenants/{tenantId:guid}/members/{userId}/roles",
            async (
                Guid tenantId,
                string userId,
                UpdateMemberRolesRequest request,
                ISender sender,
                ITenantContext tenantContext,
                CancellationToken ct) =>
                await HandleAsync(tenantId, userId, request, sender, tenantContext, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Tenants")
            .WithName(nameof(UpdateMemberRolesEndpoint))
            .WithSummary("Update tenant member roles")
            .WithDescription("Replaces a member's roles in the active tenant");
    }

    private static async Task<IResult> HandleAsync(
        Guid tenantId,
        string userId,
        UpdateMemberRolesRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken ct)
    {
        if (tenantId != tenantContext.TenantId)
        {
            return TypedResults.Forbid();
        }

        await sender.Send(new UpdateMemberRolesCommand(tenantId, userId, request.Roles), ct);
        return TypedResults.NoContent();
    }
}

public sealed record UpdateMemberRolesRequest(
    [Required(ErrorMessage = "Roles are required")]
    [MinLength(1, ErrorMessage = "At least one role is required")]
    string[]? Roles);
