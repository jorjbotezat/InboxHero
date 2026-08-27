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
    IKeycloakShadowUserProvisioningLock provisioningLocks,
    ILogger<CreateInvitationHandler> logger) : IRequestHandler<CreateInvitationCommand, CreateInvitationResponse>
{
    public async Task<CreateInvitationResponse> Handle(CreateInvitationCommand request, CancellationToken ct)
    {
        var adminClient = httpClientFactory.CreateClient("keycloak-admin");
        var realm = keycloakOptions.Value.Realm;
        var normalizedEmail = request.InviteeEmail.Trim().ToUpperInvariant();

        await using var provisioningLock = await provisioningLocks.AcquireAsync(realm, normalizedEmail, ct);
        var shadowUser = await EnsureShadowUserAsync(adminClient, realm, request.InviteeEmail, ct);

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
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception persistenceException) when (shadowUser.CreatedUserId is not null)
        {
            await DeleteCreatedShadowUserOrRethrowAsync(
                adminClient, realm, shadowUser.CreatedUserId, request.InviteeEmail, persistenceException);
            throw;
        }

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

    private async Task<ShadowUserProvisioningResult> EnsureShadowUserAsync(
        HttpClient adminClient, string realm, string email, CancellationToken ct)
    {
        try
        {
            return await EnsureShadowUserCoreAsync(adminClient, realm, email, ct);
        }
        catch (HttpRequestException exception)
        {
            logger.LogError(exception, "Keycloak could not provision or retrieve the invited account.");
            throw new KeycloakShadowUserProvisioningException(
                "Keycloak could not provision the invited account. The invitation was not created.");
        }
        catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
        {
            logger.LogError(exception, "Keycloak provisioning timed out.");
            throw new KeycloakShadowUserProvisioningException(
                "Keycloak timed out while provisioning the invited account. The invitation was not created.");
        }
        catch (Polly.Timeout.TimeoutRejectedException exception) when (!ct.IsCancellationRequested)
        {
            logger.LogError(exception, "Keycloak provisioning timed out.");
            throw new KeycloakShadowUserProvisioningException(
                "Keycloak timed out while provisioning the invited account. The invitation was not created.");
        }
    }

    private async Task<ShadowUserProvisioningResult> EnsureShadowUserCoreAsync(
        HttpClient adminClient, string realm, string email, CancellationToken ct)
    {
        if (await FindUserByEmailAsync(adminClient, realm, email, ct) is not null)
        {
            return ShadowUserProvisioningResult.Existing;
        }

        using var createResponse = await adminClient.PostAsJsonAsync(
            $"/admin/realms/{realm}/users",
            new
            {
                username = email,
                email,
                enabled = false,
                emailVerified = false
            },
            ct);

        var createdUserId = createResponse.IsSuccessStatusCode
            ? GetCreatedUserId(createResponse.Headers.Location)
            : null;

        // A concurrent invitation request can create the account after our initial lookup.
        // Treat a conflict as a successful create only after the subsequent read verifies it.
        if (!createResponse.IsSuccessStatusCode &&
            createResponse.StatusCode != System.Net.HttpStatusCode.Conflict)
        {
            logger.LogError(
                "Keycloak rejected shadow-user creation. StatusCode={StatusCode}",
                (int)createResponse.StatusCode);
            throw new KeycloakShadowUserProvisioningException(
                "Keycloak could not create the invited account. The invitation was not created.");
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var user = createdUserId is not null
                ? await FindUserByIdAsync(adminClient, realm, createdUserId, ct)
                : await FindUserByEmailAsync(adminClient, realm, email, ct);
            if (user is not null)
            {
                if (createResponse.IsSuccessStatusCode &&
                    (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase) || user.Enabled))
                {
                    logger.LogError("Keycloak created a shadow user that does not match the required disabled account state.");
                    throw new KeycloakShadowUserProvisioningException(
                        "Keycloak did not create the invited account in the required disabled state. The invitation was not created.");
                }

                return createResponse.IsSuccessStatusCode
                    ? new ShadowUserProvisioningResult(createdUserId)
                    : ShadowUserProvisioningResult.Existing;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(25 * (attempt + 1)), ct);
        }

        logger.LogError(
            "Keycloak reported shadow-user creation success or conflict, but the account could not be retrieved.");
        throw new KeycloakShadowUserProvisioningException(
            "Keycloak did not confirm the invited account was created. The invitation was not created.");
    }

    private async Task DeleteCreatedShadowUserOrRethrowAsync(
        HttpClient adminClient,
        string realm,
        string userId,
        string email,
        Exception persistenceException)
    {
        try
        {
            using var getResponse = await adminClient.GetAsync(
                $"/admin/realms/{realm}/users/{Uri.EscapeDataString(userId)}",
                CancellationToken.None);

            if (getResponse.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return;
            }

            getResponse.EnsureSuccessStatusCode();
            var user = await getResponse.Content.ReadFromJsonAsync<KeycloakUser>(CancellationToken.None)
                ?? throw new InvalidOperationException("Keycloak returned an empty created-user representation.");

            if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase) || user.Enabled)
            {
                logger.LogWarning(
                    "Not deleting the created Keycloak user because its current state no longer matches a disabled shadow user.");
                return;
            }

            using var deleteResponse = await adminClient.DeleteAsync(
                $"/admin/realms/{realm}/users/{Uri.EscapeDataString(userId)}",
                CancellationToken.None);
            deleteResponse.EnsureSuccessStatusCode();
        }
        catch (Exception compensationException)
        {
            logger.LogCritical(
                compensationException,
                "Deleting the newly created Keycloak shadow user after invitation persistence failure also failed.");
            throw new AggregateException(persistenceException, compensationException);
        }
    }

    private static async Task<KeycloakUser?> FindUserByEmailAsync(
        HttpClient adminClient, string realm, string email, CancellationToken ct)
    {
        using var response = await adminClient.GetAsync(
            $"/admin/realms/{realm}/users?email={Uri.EscapeDataString(email)}&exact=true", ct);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<KeycloakUser[]>(ct) ?? [])
            .FirstOrDefault(user => string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<KeycloakUser?> FindUserByIdAsync(
        HttpClient adminClient, string realm, string userId, CancellationToken ct)
    {
        using var response = await adminClient.GetAsync(
            $"/admin/realms/{realm}/users/{Uri.EscapeDataString(userId)}", ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<KeycloakUser>(ct);
    }

    private static string GetCreatedUserId(Uri? location)
    {
        var value = location?.OriginalString;
        const string usersPathMarker = "/users/";
        var markerIndex = value?.IndexOf(usersPathMarker, StringComparison.OrdinalIgnoreCase) ?? -1;
        if (markerIndex < 0)
        {
            throw new KeycloakShadowUserProvisioningException(
                "Keycloak did not identify the newly created invited account. The invitation was not created.");
        }

        var userId = value![(markerIndex + usersPathMarker.Length)..].Trim('/');
        if (string.IsNullOrWhiteSpace(userId) || userId.Contains('/'))
        {
            throw new KeycloakShadowUserProvisioningException(
                "Keycloak did not identify the newly created invited account. The invitation was not created.");
        }

        return Uri.UnescapeDataString(userId);
    }

    private sealed record KeycloakUser(string Id, string? Email, bool Enabled);

    private sealed record ShadowUserProvisioningResult(string? CreatedUserId)
    {
        public static readonly ShadowUserProvisioningResult Existing = new(CreatedUserId: null);
    }
}

public sealed class KeycloakShadowUserProvisioningException(string message) : Exception(message);
