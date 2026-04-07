namespace InboxHero.TenantManagementService.Features.Invitations.RevokeInvitation;

public sealed record RevokeInvitationCommand(Guid TenantId, Guid InvitationId) : IRequest;

public sealed class RevokeInvitationHandler(
    TenantManagementDbContext db,
    ILogger<RevokeInvitationHandler> logger) : IRequestHandler<RevokeInvitationCommand>
{
    public async Task Handle(RevokeInvitationCommand request, CancellationToken ct)
    {
        var invitation = await db.Invitations
            .FirstOrDefaultAsync(i => i.Id == request.InvitationId, ct)
            ?? throw new NotFoundException("Invitation not found");

        if (invitation.TenantId != request.TenantId)
            throw new BadRequestException($"Invitation {request.InvitationId} does not belong to tenant {request.TenantId}");

        invitation.Revoke();
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Invitation revoked. InvitationId={InvitationId}, TenantId={TenantId}",
            invitation.Id, invitation.TenantId);
    }
}
