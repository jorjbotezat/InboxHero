namespace InboxHero.TenantManagementService.Features.Invitations.StartHostedPasswordSetup;

public sealed record StartHostedPasswordSetupCommand(string Token) : IRequest<StartHostedPasswordSetupResponse>;

public sealed record StartHostedPasswordSetupRequest(
    [Required(ErrorMessage = "Token is required")]
    string Token);

public sealed record StartHostedPasswordSetupResponse(
    string Message,
    DateTime ExpiresAt);

public sealed class StartHostedPasswordSetupHandler(
    TenantManagementDbContext db,
    IInvitationLookup invitationLookup,
    IKeycloakService keycloakService,
    IOptions<TenantManagementOptions> serviceOptions,
    ILogger<StartHostedPasswordSetupHandler> logger) : IRequestHandler<StartHostedPasswordSetupCommand, StartHostedPasswordSetupResponse>
{
    public async Task<StartHostedPasswordSetupResponse> Handle(StartHostedPasswordSetupCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            throw new BadRequestException("Token is required.");
        }

        var tokenHash = InvitationTokenHasher.HashToken(request.Token);
        var invitation = await invitationLookup.GetByTokenHashAsync(tokenHash, cancellationToken)
            ?? throw new NotFoundException("Invitation not found.");

        invitation.EnsureCanBeAccepted();

        var keycloakUser = await keycloakService.GetUserByEmailAsync(invitation.InviteeEmail, cancellationToken)
            ?? throw new NotFoundException($"Keycloak user for {invitation.InviteeEmail} not found.");

        var requiresPassword = await keycloakService.RequiresPasswordSetupAsync(keycloakUser.Id, cancellationToken);
        if (!requiresPassword)
        {
            throw new BadRequestException("User has already configured their password.");
        }

        // Generate completion token for the password setup redirect callback
        var rawCompletionToken = InvitationTokenHasher.GenerateToken();
        var completionTokenHash = InvitationTokenHasher.HashToken(rawCompletionToken);

        invitation.MarkPasswordSetupStarted(completionTokenHash);
        await db.SaveChangesAsync(cancellationToken);

        var frontendBaseUrl = serviceOptions.Value.FrontendBaseUrl.TrimEnd('/');
        var redirectUri = $"{frontendBaseUrl}/auth/accept-invitation?completionToken={rawCompletionToken}&complete=true";

        logger.LogInformation("Dispatching password setup email for user {UserId} with redirect to {RedirectUri}",
            keycloakUser.Id, redirectUri);

        var frontendClientId = !string.IsNullOrWhiteSpace(serviceOptions.Value.FrontendClientId)
            ? serviceOptions.Value.FrontendClientId
            : "inboxhero-web";

        await keycloakService.SendExecuteActionsEmailAsync(
            keycloakUser.Id,
            frontendClientId,
            redirectUri,
            ["UPDATE_PASSWORD"],
            cancellationToken);

        return new StartHostedPasswordSetupResponse(
            Message: "Password setup instructions have been sent to your email.",
            ExpiresAt: invitation.ExpiresAt);
    }
}
