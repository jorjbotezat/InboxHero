using InboxHero.TenantManagementService.Features.Invitations;
using InboxHero.TenantManagementService.Features.Invitations.Services;

namespace InboxHero.TenantManagementService.Features.Invitations.StartHostedPasswordSetup;

public sealed record StartHostedPasswordSetupCommand(string Token) : IRequest;

public sealed class StartHostedPasswordSetupHandler(
    TenantManagementDbContext db,
    IInvitationLookup invitationLookup,
    IKeycloakService keycloakService,
    IOptions<TenantManagementOptions> serviceOptions,
    ILogger<StartHostedPasswordSetupHandler> logger) : IRequestHandler<StartHostedPasswordSetupCommand>
{
    private const string FrontendClientId = "inboxhero-web";
    private const string UpdatePasswordAction = "UPDATE_PASSWORD";

    public async Task Handle(StartHostedPasswordSetupCommand request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var invitation = await invitationLookup.GetInvitationByTokenForUpdateAsync(request.Token, ct);

        invitation.EnsureCanBeAccepted();

        if (invitation.PasswordSetupStartedAt.HasValue && !string.IsNullOrWhiteSpace(invitation.HostedSetupCompletionTokenHash))
        {
            logger.LogInformation(
                "Hosted password setup already started for invitation {InvitationId}; replay request ignored.",
                invitation.Id);
            await transaction.CommitAsync(ct);
            return;
        }

        var user = await keycloakService.GetUserByEmailAsync(
            invitation.InviteeEmail,
            ct);

        var requiresPasswordSetup = await keycloakService.RequiresPasswordSetupAsync(
            user.Id,
            ct);

        if (!requiresPasswordSetup)
        {
            throw new BadRequestException("This invited account already has a password. Sign in with Keycloak to accept the invitation.");
        }

        var completionToken = Base64UrlTextEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var completionTokenHash = InvitationTokenHasher.Hash(completionToken);
        invitation.MarkPasswordSetupStarted(completionTokenHash);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        try
        {
            var requiredActions = MembershipAttributesBuilder.MergeRequiredActions(user, UpdatePasswordAction);
            await keycloakService.UpdateUserStateAsync(user.Id, true, requiredActions, ct);

            var redirectUri = $"{serviceOptions.Value.FrontendBaseUrl}/auth/accept-invitation?completionToken={Uri.EscapeDataString(completionToken)}&complete=true";
            await keycloakService.SendExecuteActionsEmailAsync(
                user.Id,
                FrontendClientId,
                redirectUri,
                [UpdatePasswordAction],
                ct);
        }
        catch
        {
            try
            {
                await keycloakService.UpdateUserStateAsync(user.Id, user.Enabled, user.RequiredActions, ct);
            }
            catch (Exception rollbackEx)
            {
                logger.LogError(
                    rollbackEx,
                    "Failed to restore Keycloak user {UserId} after hosted password setup initiation failed for invitation {InvitationId}.",
                    user.Id,
                    invitation.Id);
            }

            invitation.ResetPasswordSetupStarted();
            await db.SaveChangesAsync(ct);
            throw;
        }

        logger.LogInformation(
            "Triggered hosted Keycloak password setup for invitation {InvitationId} and user {UserId}",
            invitation.Id,
            user.Id);
    }
}
