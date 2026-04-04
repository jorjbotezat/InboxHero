using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace InboxHero.TenantManagementService.Features.Invitations.AcceptInvitation;

public sealed record AcceptInvitationCommand(string Token) : IRequest;

public sealed class AcceptInvitationHandler(
    TenantManagementDbContext db,
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<AcceptInvitationHandler> logger) : IRequestHandler<AcceptInvitationCommand>
{
    public async Task Handle(AcceptInvitationCommand request, CancellationToken ct)
    {
        var invitation = await db.Invitations
            .FirstOrDefaultAsync(i => i.Token == request.Token, ct)
            ?? throw new InvalidOperationException("Invitation not found");

        if (!invitation.IsValid)
            throw new InvalidOperationException("Invitation is expired, consumed, or revoked");

        var adminClient = httpClientFactory.CreateClient("keycloak-admin");
        var realm = configuration["Keycloak:realm"] ?? "inboxhero";

        // TODO: Add admin service account token to Authorization header

        // Find user by email
        var usersResponse = await adminClient.GetAsync(
            $"/admin/realms/{realm}/users?email={Uri.EscapeDataString(invitation.InviteeEmail)}&exact=true", ct);
        var users = await usersResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement[]>(ct) ?? [];
        
        if (users.Length == 0)
            throw new InvalidOperationException("User not found in Keycloak");

        var user = users[0];
        var userId = user.GetProperty("id").GetString()!;

        // Enable user
        logger.LogInformation("Enabling user {UserId} for email {Email}", userId, invitation.InviteeEmail);
        await adminClient.PutAsJsonAsync(
            $"/admin/realms/{realm}/users/{userId}",
            new { enabled = true }, ct);

        // Add user to group (group ID = TenantId string)
        logger.LogInformation("Adding user {UserId} to tenant group {TenantId}", userId, invitation.TenantId);
        await adminClient.PutAsync(
            $"/admin/realms/{realm}/users/{userId}/groups/{invitation.TenantId}", null, ct);

        // Mark invitation consumed
        invitation.ConsumedAt = DateTime.UtcNow;

        // Upsert TenantMembership
        var membership = await db.TenantMemberships
            .FirstOrDefaultAsync(m => m.TenantId == invitation.TenantId && m.UserId == userId, ct);
        
        if (membership is null)
        {
            logger.LogInformation("Creating new membership for user {UserId} in tenant {TenantId}",
                userId, invitation.TenantId);
            db.TenantMemberships.Add(new TenantMembership
            {
                TenantId = invitation.TenantId,
                UserId = userId,
                UserEmail = invitation.InviteeEmail,
                Roles = invitation.Roles
            });
        }
        else
        {
            logger.LogInformation("Updating existing membership for user {UserId} in tenant {TenantId}",
                userId, invitation.TenantId);
            membership.Roles = invitation.Roles;
        }

        await db.SaveChangesAsync(ct);

        logger.LogInformation("Invitation accepted. InvitationId={InvitationId}, UserId={UserId}, TenantId={TenantId}",
            invitation.Id, userId, invitation.TenantId);
    }
}
