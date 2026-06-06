using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MediatR;
using InboxHero.Shared.Auth;
using InboxHero.Shared.Exceptions;
using InboxHero.TenantManagementService.Domain;
using InboxHero.TenantManagementService.Infrastructure.DbContexts;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;

namespace InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;

public sealed record CreateInvitationCommand(
    Guid TenantId,
    string InviteeEmail,
    IReadOnlyCollection<string> Roles) : IRequest<CreateInvitationResponse>;

public sealed class CreateInvitationHandler(
    TenantManagementDbContext db,
    IKeycloakService keycloakService,
    IOptions<TenantManagementOptions> serviceOptions,
    ILogger<CreateInvitationHandler> logger) : IRequestHandler<CreateInvitationCommand, CreateInvitationResponse>
{
    private static readonly HashSet<string> AllowedTenantRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        InboxHeroRoles.TenantOwner,
        InboxHeroRoles.CampaignManager,
        InboxHeroRoles.TemplateDesigner,
        InboxHeroRoles.ContactManager,
        InboxHeroRoles.Analyst
    };

    public async Task<CreateInvitationResponse> Handle(CreateInvitationCommand request, CancellationToken ct)
    {
        if (request.Roles is null || request.Roles.Count == 0)
        {
            throw new BadRequestException("Roles must not be null or empty. Provide at least one role.");
        }

        var distinctRoles = request.Roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        var invalidRoles = distinctRoles.Where(r => !AllowedTenantRoles.Contains(r)).ToArray();
        if (invalidRoles.Length > 0)
        {
            throw new BadRequestException($"Invalid roles: {string.Join(", ", invalidRoles)}. Allowed roles are: {string.Join(", ", AllowedTenantRoles.OrderBy(role => role, StringComparer.Ordinal))}");
        }

        // Redundancy Check 1: User is already a member of the tenant
        var isAlreadyMember = await db.TenantMemberships.AnyAsync(
            m => m.TenantId == request.TenantId && m.UserEmail == request.InviteeEmail,
            ct);

        if (isAlreadyMember)
        {
            throw new ConflictException($"User with email {request.InviteeEmail} is already a member of this tenant.");
        }

        // Redundancy Check 2: Active (valid, not consumed, not revoked, not expired) invitation already exists
        var activeInvitationExists = await db.Invitations.AnyAsync(
            i => i.TenantId == request.TenantId 
                 && i.InviteeEmail == request.InviteeEmail 
                 && i.ConsumedAt == null 
                 && i.RevokedAt == null 
                 && i.ExpiresAt > DateTime.UtcNow,
            ct);

        if (activeInvitationExists)
        {
            throw new ConflictException($"An active invitation already exists for {request.InviteeEmail} in this tenant.");
        }

        await keycloakService.EnsureUserExistsByEmailAsync(request.InviteeEmail, ct);

        // Generate secure token (raw, returned to caller but never stored)
        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var rawToken = Base64UrlTextEncoder.Encode(tokenBytes);
        
        // Hash the token before storing (SHA256)
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

        var invitation = Invitation.Create(
            request.TenantId,
            request.InviteeEmail,
            request.Roles,
            tokenHash,
            DateTime.UtcNow.AddHours(72));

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
