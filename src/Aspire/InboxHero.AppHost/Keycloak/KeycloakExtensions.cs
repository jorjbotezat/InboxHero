namespace InboxHero.AppHost.Keycloak;

public static class KeycloakExtensions
{
    /// <summary>
    /// Wires Keycloak JWT authentication into a service.
    /// Injects <c>Keycloak__auth-server-url</c> so <c>AddInboxHeroAuth</c>
    /// receives the correct authority at runtime instead of falling back to
    /// the HTTP URL in appsettings.json, which would cause JwtBearer to throw
    /// because <c>RequireHttpsMetadata</c> defaults to <c>true</c>.
    /// </summary>
    public static IResourceBuilder<TResource> WithKeycloakAuth<TResource>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<KeycloakResource> keycloak)
        where TResource : IResourceWithEnvironment, IResourceWithWaitSupport
    {
        return builder
            .WithReference(keycloak)
            .WaitFor(keycloak)
            .WithEnvironment("Keycloak__auth-server-url", keycloak.GetEndpoint("http"));
    }

    /// <summary>
    /// Injects the Keycloak admin API credentials for services that use the Keycloak admin client.
    /// Call <see cref="WithKeycloakAuth{TResource}"/> first — it handles the reference and wait.
    /// 
    /// The admin client secret is managed via Aspire ParameterResource and can be configured
    /// via the Aspire Dashboard or stored securely in `.aspire/secrets.json`.
    /// 
    /// Injects:
    /// - KeycloakAdmin__AuthServerUrl: Keycloak server URL
    /// - KeycloakAdmin__Realm: The Keycloak realm name (inboxhero)
    /// - KeycloakAdmin__Resource: The admin client ID (inboxhero-backend)
    /// - KeycloakAdmin__Credentials__Secret: The admin client secret (from ParameterResource)
    /// </summary>
    public static IResourceBuilder<TResource> WithKeycloakAdminApi<TResource>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<KeycloakResource> keycloak,
        IResourceBuilder<ParameterResource> adminClientSecretParameter)
        where TResource : IResourceWithEnvironment
    {
        // Use the parameter resource (properly handles secrets in Aspire)
        return builder
            .WithReference(keycloak)
            .WithEnvironment("KeycloakAdmin__AuthServerUrl", keycloak.GetEndpoint("http"))
            .WithEnvironment("KeycloakAdmin__Realm", "inboxhero")
            .WithEnvironment("KeycloakAdmin__Resource", "inboxhero-backend")
            .WithEnvironment("KeycloakAdmin__Credentials__Secret", adminClientSecretParameter);
    }
}
