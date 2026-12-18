namespace InboxHero.TenantManagementService.Features.Tenants.UpdateMemberRoles;

public sealed class UpdateMemberRolesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("/tenants/{tenantId:guid}/members/{userId}/roles",
            async (Guid tenantId, string userId, UpdateMemberRolesRequest request, ISender sender, ITenantContext tenantContext, CancellationToken ct) =>
                await HandleAsync(tenantId, userId, request, sender, tenantContext, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces<UpdateMemberRolesResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .WithTags("Tenants")
            .WithName(nameof(UpdateMemberRolesEndpoint))
            .WithSummary("Update tenant member roles")
            .WithDescription("Updates the assigned roles for a tenant member and synchronizes with Keycloak");
    }

    private static async Task<IResult> HandleAsync(
        Guid tenantId,
        string userId,
        UpdateMemberRolesRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken ct)
    {
        var isPlatformAdmin = tenantContext.Roles.Contains(InboxHeroRoles.PlatformAdmin);
        if (tenantId != tenantContext.TenantId && !isPlatformAdmin)
        {
            return TypedResults.Forbid();
        }

        var command = new UpdateMemberRolesCommand(tenantId, userId, request.Roles);
        var result = await sender.Send(command, ct);
        return TypedResults.Ok(result);
    }
}

public sealed record UpdateMemberRolesRequest(
    [Required(ErrorMessage = "Roles are required")]
    [MinLength(1, ErrorMessage = "At least one role is required")]
    string[] Roles);

public sealed record UpdateMemberRolesResponse(
    string UserId,
    string[] Roles);
