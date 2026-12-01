namespace InboxHero.TenantManagementService.Features.Invitations.RevokeInvitation;

public sealed record RevokeInvitationCommand(Guid InvitationId, Guid TenantId, bool IsPlatformAdmin) : IRequest;

public sealed class RevokeInvitationHandler(
    TenantManagementDbContext db,
    ILogger<RevokeInvitationHandler> logger) : IRequestHandler<RevokeInvitationCommand>
{
    public async Task Handle(RevokeInvitationCommand request, CancellationToken cancellationToken)
    {
        var invitation = await db.Invitations
            .FirstOrDefaultAsync(i => i.Id == request.InvitationId, cancellationToken)
            ?? throw new NotFoundException("Invitation not found.");

        if (!request.IsPlatformAdmin && invitation.TenantId != request.TenantId)
        {
            throw new ForbiddenException("Cannot revoke invitations belonging to another tenant.");
        }

        invitation.Revoke();
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Invitation revoked successfully. InvitationId={InvitationId}, TenantId={TenantId}",
            invitation.Id, invitation.TenantId);
    }
}
