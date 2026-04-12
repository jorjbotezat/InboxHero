namespace InboxHero.TenantManagementService.Features.Invitations.RevokeInvitation;

public sealed class RevokeInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete("/tenants/{tenantId:guid}/invitations/{invitationId:guid}",
            async (Guid tenantId, Guid invitationId, ISender sender, ITenantContext tenantContext, CancellationToken ct) =>
                await HandleAsync(tenantId, invitationId, sender, tenantContext, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithTags("Invitations")
            .WithName(nameof(RevokeInvitationEndpoint))
            .WithSummary("Revoke an invitation")
            .WithDescription("Revokes a pending invitation");
    }

    private static async Task<IResult> HandleAsync(
        Guid tenantId,
        Guid invitationId,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken ct)
    {
        // Validate route tenantId matches active tenant context
        if (tenantId != tenantContext.TenantId)
        {
            return TypedResults.Forbid();
        }

        var command = new RevokeInvitationCommand(tenantId, invitationId);
        await sender.Send(command, ct);
        return TypedResults.NoContent();
    }
}
