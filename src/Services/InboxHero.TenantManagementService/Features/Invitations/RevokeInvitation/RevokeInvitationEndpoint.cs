using InboxHero.Shared.Auth;
using InboxHero.Shared.Endpoints;
using MediatR;

namespace InboxHero.TenantManagementService.Features.Invitations.RevokeInvitation;

public sealed class RevokeInvitationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete("/tenants/{tenantId:guid}/invitations/{invitationId:guid}",
            async (Guid tenantId, Guid invitationId, ISender sender, CancellationToken ct) =>
                await HandleAsync(invitationId, sender, ct))
            .RequireAuthorization(InboxHeroPolicies.RequiresTenantOwner)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Invitations")
            .WithName(nameof(RevokeInvitationEndpoint))
            .WithSummary("Revoke an invitation")
            .WithDescription("Revokes a pending invitation");
    }

    private static async Task<NoContent> HandleAsync(
        Guid invitationId,
        ISender sender,
        CancellationToken ct)
    {
        var command = new RevokeInvitationCommand(invitationId);
        await sender.Send(command, ct);
        return TypedResults.NoContent();
    }
}
