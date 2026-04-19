namespace InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;

public sealed record CreateInvitationCommand(
    Guid TenantId,
    string InviteeEmail,
    string[] Roles) : IRequest<CreateInvitationResponse>;

public sealed class CreateInvitationHandler(
    TenantManagementDbContext db,
    IHttpClientFactory httpClientFactory,
    IOptions<KeycloakAdminOptions> keycloakOptions,
    IOptions<TenantManagementOptions> serviceOptions,
    ILogger<CreateInvitationHandler> logger) : IRequestHandler<CreateInvitationCommand, CreateInvitationResponse>
{
    public async Task<CreateInvitationResponse> Handle(CreateInvitationCommand request, CancellationToken ct)
    {
        var adminClient = httpClientFactory.CreateClient("keycloak-admin");
        var realm = keycloakOptions.Value.Realm;

        // Check if user exists
        var usersResponse = await adminClient.GetAsync(
            $"/admin/realms/{realm}/users?email={Uri.EscapeDataString(request.InviteeEmail)}&exact=true", ct);
        usersResponse.EnsureSuccessStatusCode();
        var users = await usersResponse.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];

        if (users.Length == 0)
        {
            // Create shadow user
            logger.LogInformation("Creating shadow user for {Email}", request.InviteeEmail);
            var createResponse = await adminClient.PostAsJsonAsync(
                $"/admin/realms/{realm}/users",
                new { email = request.InviteeEmail, enabled = false, emailVerified = false }, ct);
            createResponse.EnsureSuccessStatusCode();
        }

        // Generate secure token (raw, returned to caller but never stored)
        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var rawToken = Base64UrlTextEncoder.Encode(tokenBytes);
        
        // Hash the token before storing (SHA256)
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

        var invitation = new Invitation
        {
            TenantId = request.TenantId,
            InviteeEmail = new EmailAddress(request.InviteeEmail),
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
            InviteeEmail: invitation.InviteeEmail.Value,
            ExpiresAt: invitation.ExpiresAt,
            InvitationUrl: invitationUrl);
    }
}
