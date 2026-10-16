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
    public async Task<InvitationPreviewResponse> Handle(GetInvitationPreviewQuery request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            throw new BadRequestException("Token is required.");
        }

        var tokenHash = InvitationTokenHasher.HashToken(request.Token);
        var invitation = await invitationLookup.GetByTokenHashAsync(tokenHash, ct)
            ?? throw new NotFoundException("Invitation not found.");

        invitation.EnsureCanBeAccepted();

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == invitation.TenantId, ct)
            ?? throw new NotFoundException($"Tenant {invitation.TenantId} not found.");

        var keycloakUser = await keycloakService.GetUserByEmailAsync(invitation.InviteeEmail, ct);
        var requiresPassword = keycloakUser is null || await keycloakService.RequiresPasswordSetupAsync(keycloakUser.Id, ct);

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
