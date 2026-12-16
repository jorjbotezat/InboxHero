namespace InboxHero.TenantManagementService.Features.Invitations.GetInvitationPreview;

public sealed record GetInvitationPreviewQuery(string Token) : IRequest<InvitationPreviewResponse>;

public sealed record InvitationPreviewResponse(
    string TenantName,
    string InviteeEmail,
    string[] Roles,
    DateTime ExpiresAt,
    bool RequiresPasswordSetup);

public sealed class GetInvitationPreviewHandler(
    TenantManagementDbContext db,
    IInvitationLookup invitationLookup,
    IKeycloakService keycloakService,
    ILogger<GetInvitationPreviewHandler> logger) : IRequestHandler<GetInvitationPreviewQuery, InvitationPreviewResponse>
{
    public async Task<InvitationPreviewResponse> Handle(GetInvitationPreviewQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            throw new BadRequestException("Token is required.");
        }

        var tokenHash = InvitationTokenHasher.HashToken(request.Token);
        var invitation = await invitationLookup.GetByTokenHashAsync(tokenHash, cancellationToken)
            ?? throw new NotFoundException("Invitation not found.");

        invitation.EnsureCanBeAccepted();

        var tenant = await db.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == invitation.TenantId, cancellationToken)
            ?? throw new NotFoundException($"Tenant {invitation.TenantId} not found.");

        var keycloakUser = await keycloakService.GetUserByEmailAsync(invitation.InviteeEmail, cancellationToken);
        var requiresPassword = keycloakUser is null || await keycloakService.RequiresPasswordSetupAsync(keycloakUser.Id, cancellationToken);

        logger.LogInformation("Retrieved invitation preview. InvitationId={InvitationId}, TenantName={TenantName}, RequiresPassword={RequiresPassword}",
            invitation.Id, tenant.Name, requiresPassword);

        return new InvitationPreviewResponse(
            TenantName: tenant.Name,
            InviteeEmail: invitation.InviteeEmail,
            Roles: invitation.Roles,
            ExpiresAt: invitation.ExpiresAt,
            RequiresPasswordSetup: requiresPassword);
    }
}
