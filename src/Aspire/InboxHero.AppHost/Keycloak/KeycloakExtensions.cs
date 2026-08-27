namespace InboxHero.AppHost.Keycloak;

public static class KeycloakExtensions
{
    private const string DevelopmentBackendClientSecret = "dev-secret-inboxhero-backend";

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
    /// Injects the Keycloak admin API URL for services that use the Keycloak admin client.
    /// Call <see cref="WithKeycloakAuth{TResource}"/> first — it handles the reference and wait.
    /// The injected secret matches the local realm export's <c>inboxhero-backend</c> client only.
    /// Production deployments must supply their own <c>KeycloakAdmin__Credentials__Secret</c>.
    /// </summary>
    public static IResourceBuilder<TResource> WithKeycloakAdminApi<TResource>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<KeycloakResource> keycloak)
        where TResource : IResourceWithEnvironment
    {
        return builder
            .WithEnvironment("KeycloakAdmin__AuthServerUrl", keycloak.GetEndpoint("http"))
            .WithEnvironment("KeycloakAdmin__Credentials__Secret", DevelopmentBackendClientSecret);
    }
}
