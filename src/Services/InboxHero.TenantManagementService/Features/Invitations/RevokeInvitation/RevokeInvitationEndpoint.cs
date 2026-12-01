namespace InboxHero.TenantManagementService.Features.Invitations.RevokeInvitation;

public sealed class RevokeInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/invitations/{id:guid}/revoke",
            async (Guid id, ISender sender, ITenantContext tenantContext, CancellationToken ct) =>
                await HandleAsync(id, sender, tenantContext, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithTags("Invitations")
            .WithName(nameof(RevokeInvitationEndpoint))
            .WithSummary("Revoke an invitation")
            .WithDescription("Revokes a pending invitation for the active tenant");
    }

    private static async Task<IResult> HandleAsync(
        Guid id,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken ct)
    {
        var isPlatformAdmin = tenantContext.Roles.Contains(InboxHeroRoles.PlatformAdmin);
        if (tenantContext.TenantId == Guid.Empty && !isPlatformAdmin)
        {
            return TypedResults.Forbid();
        }

        var command = new RevokeInvitationCommand(id, tenantContext.TenantId, isPlatformAdmin);
        await sender.Send(command, ct);
        return TypedResults.NoContent();
    }
}
