namespace InboxHero.TenantManagementService.Features.Invitations.RevokeInvitation;

public sealed record RevokeInvitationCommand(Guid TenantId, Guid InvitationId) : IRequest;

public sealed class RevokeInvitationHandler(
    TenantManagementDbContext db,
    ILogger<RevokeInvitationHandler> logger) : IRequestHandler<RevokeInvitationCommand>
{
    public async Task Handle(RevokeInvitationCommand request, CancellationToken ct)
    {
        var invitation = await db.Invitations
            .FirstOrDefaultAsync(i => i.TenantId == request.TenantId && i.Id == request.InvitationId, ct)
            ?? throw new NotFoundException("Invitation not found");

        invitation.Revoke();
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Invitation revoked. InvitationId={InvitationId}, TenantId={TenantId}",
            invitation.Id, invitation.TenantId);
    }
}
