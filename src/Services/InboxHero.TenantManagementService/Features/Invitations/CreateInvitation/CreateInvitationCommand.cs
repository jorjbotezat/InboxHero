using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using MediatR;
using Microsoft.AspNetCore.WebUtilities;
using System.Security.Cryptography;

namespace InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;

public sealed record CreateInvitationCommand(
    Guid TenantId,
    string InviteeEmail,
    string[] Roles) : IRequest<string>;

public sealed class CreateInvitationHandler(
    TenantManagementDbContext db,
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<CreateInvitationHandler> logger) : IRequestHandler<CreateInvitationCommand, string>
{
    public async Task<string> Handle(CreateInvitationCommand request, CancellationToken ct)
    {
        var adminClient = httpClientFactory.CreateClient("keycloak-admin");
        var realm = configuration["Keycloak:realm"] ?? "inboxhero";

        // TODO: Add admin service account token to Authorization header
        
        // Check if user exists
        var usersResponse = await adminClient.GetAsync(
            $"/admin/realms/{realm}/users?email={Uri.EscapeDataString(request.InviteeEmail)}&exact=true", ct);
        var users = await usersResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement[]>(ct);

        if (users?.Length == 0)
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
            ExpiresAt = DateTime.UtcNow.AddHours(72),
            CreatedAt = DateTime.UtcNow
        };

        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Invitation created. InvitationId={InvitationId}, TenantId={TenantId}, Email={Email}",
            invitation.Id, invitation.TenantId, invitation.InviteeEmail);

        var baseUrl = configuration["BaseUrl"] ?? "https://localhost:5115";
        return $"{baseUrl}/accept-invitation?token={token}";
    }
}
