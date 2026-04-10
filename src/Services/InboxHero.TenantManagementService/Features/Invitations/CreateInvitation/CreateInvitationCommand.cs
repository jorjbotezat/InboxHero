namespace InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;

public sealed record CreateInvitationCommand(
    Guid TenantId,
    string InviteeEmail,
    string[] Roles) : IRequest<Invitation>;

public sealed class CreateInvitationHandler(
    TenantManagementDbContext db,
    IHttpClientFactory httpClientFactory,
    IOptions<KeycloakAdminOptions> keycloakOptions,
    ILogger<CreateInvitationHandler> logger) : IRequestHandler<CreateInvitationCommand, Invitation>
{
    public async Task<Invitation> Handle(CreateInvitationCommand request, CancellationToken ct)
    {
        var adminClient = httpClientFactory.CreateClient("keycloak-admin");
        var realm = keycloakOptions.Value.Realm;

        // Check if user exists
        var usersResponse = await adminClient.GetAsync(
            $"/admin/realms/{realm}/users?email={Uri.EscapeDataString(request.InviteeEmail)}&exact=true", ct);
        usersResponse.EnsureSuccessStatusCode();
        var users = await usersResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement[]>(ct) ?? [];

        if (users.Length == 0)
        {
            // Create shadow user
            logger.LogInformation("Creating shadow user for {Email}", request.InviteeEmail);
            var createResponse = await adminClient.PostAsJsonAsync(
                $"/admin/realms/{realm}/users",
                new { email = request.InviteeEmail, enabled = false, emailVerified = false }, ct);
            createResponse.EnsureSuccessStatusCode();
        }

        // Generate secure token
        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var token = Base64UrlTextEncoder.Encode(tokenBytes);

        var invitation = new Invitation
        {
            TenantId = request.TenantId,
            InviteeEmail = request.InviteeEmail,
            Roles = request.Roles,
            Token = token,
            ExpiresAt = DateTime.UtcNow.AddHours(72)
        };

        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Invitation created. InvitationId={InvitationId}, TenantId={TenantId}, Email={Email}",
            invitation.Id, invitation.TenantId, invitation.InviteeEmail);

        return invitation;
    }
}
