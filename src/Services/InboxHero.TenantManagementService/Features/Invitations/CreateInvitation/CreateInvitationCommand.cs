namespace InboxHero.TenantManagementService.Features.Invitations.CreateInvitation;

public sealed record CreateInvitationCommand(
    Guid TenantId,
    string InviteeEmail,
    string[] Roles) : IRequest<CreateInvitationResponse>;

public sealed record CreateInvitationResponse(
    Guid Id,
    string InviteeEmail,
    DateTime ExpiresAt,
    string InvitationUrl);

public sealed class CreateInvitationHandler(
    TenantManagementDbContext db,
    IKeycloakService keycloakService,
    IInvitationLookup invitationLookup,
    IOptions<TenantManagementOptions> serviceOptions,
    ILogger<CreateInvitationHandler> logger) : IRequestHandler<CreateInvitationCommand, CreateInvitationResponse>
{
    private static readonly HashSet<string> AllowedRoles =
    [
        with(StringComparer.OrdinalIgnoreCase),
        InboxHeroRoles.TenantOwner,
        InboxHeroRoles.CampaignManager,
        InboxHeroRoles.TemplateDesigner,
        InboxHeroRoles.ContactManager,
        InboxHeroRoles.Analyst
    ];

    public async Task<CreateInvitationResponse> Handle(CreateInvitationCommand request, CancellationToken cancellationToken)
    {
        var email = ValidateAndNormalizeEmail(request);
        await EnsureCanInviteAsync(request.TenantId, email, cancellationToken);

        // Ensure shadow user in Keycloak
        await keycloakService.EnsureUserExistsByEmailAsync(email, cancellationToken);

        // Generate 32-byte secure token and hash
        var rawToken = InvitationTokenHasher.GenerateToken();
        var tokenHash = InvitationTokenHasher.HashToken(rawToken);

        var invitation = new Invitation
        {
            TenantId = request.TenantId,
            InviteeEmail = email,
            Roles = request.Roles,
            Token = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddHours(72)
        };

        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Invitation created. InvitationId={InvitationId}, TenantId={TenantId}, Email={Email}",
            invitation.Id, invitation.TenantId, invitation.InviteeEmail);

        var frontendBaseUrl = serviceOptions.Value.FrontendBaseUrl.TrimEnd('/');
        var invitationUrl = $"{frontendBaseUrl}/auth/accept-invitation?token={rawToken}";

        return new CreateInvitationResponse(
            Id: invitation.Id,
            InviteeEmail: invitation.InviteeEmail,
            ExpiresAt: invitation.ExpiresAt,
            InvitationUrl: invitationUrl);
    }

    private static string ValidateAndNormalizeEmail(CreateInvitationCommand request)
    {
        if (string.IsNullOrWhiteSpace(request.InviteeEmail))
        {
            throw new BadRequestException("Invitee email is required.");
        }

        if (request.Roles == null || request.Roles.Length == 0)
        {
            throw new BadRequestException("At least one role is required.");
        }

        if (Array.FindIndex(request.Roles, role => !AllowedRoles.Contains(role)) is var invalidIndex and >= 0)
        {
            throw new BadRequestException($"Invalid role '{request.Roles[invalidIndex]}'. Allowed roles are: {string.Join(", ", AllowedRoles)}.");
        }

        return request.InviteeEmail.Trim().ToLowerInvariant();
    }

    private async Task EnsureCanInviteAsync(Guid tenantId, string email, CancellationToken cancellationToken)
    {
        var tenantExists = await db.Tenants.AnyAsync(t => t.Id == tenantId, cancellationToken);
        if (!tenantExists)
        {
            throw new NotFoundException($"Tenant {tenantId} not found.");
        }

        // Check if user is already a member of this tenant
        var isAlreadyMember = await db.TenantMemberships.AnyAsync(
            m => m.TenantId == tenantId && m.UserEmail == email, cancellationToken);
        if (isAlreadyMember)
        {
            throw new ConflictException("User is already a member of this tenant.");
        }

        // Check if there is an active pending invitation
        var hasActiveInvite = await invitationLookup.HasActiveInvitationAsync(tenantId, email, cancellationToken);
        if (hasActiveInvite)
        {
            throw new ConflictException("An active invitation already exists for this email address.");
        }
    }
}
