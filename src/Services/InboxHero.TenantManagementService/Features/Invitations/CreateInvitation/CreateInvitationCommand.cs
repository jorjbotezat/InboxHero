namespace InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;

public sealed record CreateInvitationCommand(
    Guid TenantId,
    string InviteeEmail,
    string[] Roles) : IRequest<CreateInvitationResponse>;

public sealed class CreateInvitationHandler(
    TenantManagementDbContext db,
    IKeycloakService keycloakService,
    IOptions<TenantManagementOptions> serviceOptions,
    ILogger<CreateInvitationHandler> logger) : IRequestHandler<CreateInvitationCommand, CreateInvitationResponse>
{
    public async Task<CreateInvitationResponse> Handle(CreateInvitationCommand request, CancellationToken ct)
    {
        await keycloakService.EnsureUserExistsByEmailAsync(request.InviteeEmail, ct);

        // Generate secure token (raw, returned to caller but never stored)
        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var rawToken = Base64UrlTextEncoder.Encode(tokenBytes);
        
        // Hash the token before storing (SHA256)
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

        var invitation = new Invitation
        {
            TenantId = request.TenantId,
            InviteeEmail = request.InviteeEmail,
            Roles = request.Roles,
            Token = tokenHash,  // Store hash, not raw token
            ExpiresAt = DateTime.UtcNow.AddHours(72)
        };

        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Invitation created. InvitationId={InvitationId}, TenantId={TenantId}, Email={Email}",
            invitation.Id, invitation.TenantId, invitation.InviteeEmail);

        var frontendBaseUrl = serviceOptions.Value.FrontendBaseUrl;
        var invitationUrl = $"{frontendBaseUrl}/auth/accept-invitation?token={rawToken}";

        return new CreateInvitationResponse(
            InvitationId: invitation.Id,
            InviteeEmail: invitation.InviteeEmail,
            ExpiresAt: invitation.ExpiresAt,
            InvitationUrl: invitationUrl);
    }
}
