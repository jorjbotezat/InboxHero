using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace InboxHero.TenantManagementService.Features.Invitations.RevokeInvitation;

public sealed record RevokeInvitationCommand(Guid InvitationId) : IRequest;

public sealed class RevokeInvitationHandler(
    TenantManagementDbContext db,
    ILogger<RevokeInvitationHandler> logger) : IRequestHandler<RevokeInvitationCommand>
{
    public async Task Handle(RevokeInvitationCommand request, CancellationToken ct)
    {
        var invitation = await db.Invitations
            .FirstOrDefaultAsync(i => i.Id == request.InvitationId, ct)
            ?? throw new InvalidOperationException("Invitation not found");

        if (invitation.IsRevoked)
            throw new InvalidOperationException("Invitation is already revoked");

        invitation.RevokedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Invitation revoked. InvitationId={InvitationId}, TenantId={TenantId}",
            invitation.Id, invitation.TenantId);
    }
}
