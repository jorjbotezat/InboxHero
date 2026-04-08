namespace InboxHero.AppHost;

/// <summary>
/// Extension methods for wiring common infrastructure references onto Aspire project builders.
/// </summary>
internal static class AppHostExtensions
{
    /// <summary>
    /// Wires the standard Keycloak dependencies onto a service:
    /// <list type="bullet">
    ///   <item><see cref="ResourceBuilderExtensions.WithReference{T}"/> — registers the connection string</item>
    ///   <item><see cref="ResourceBuilderExtensions.WaitFor{T}"/> — delays startup until Keycloak is healthy</item>
    ///   <item><c>Keycloak__auth-server-url</c> env var — overrides the JWT authority URL at runtime</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// Services that also need <c>KeycloakAdmin__AuthServerUrl</c> (e.g. TenantManagementService)
    /// should chain an additional <c>.WithEnvironment(...)</c> call after this one.
    /// </remarks>
    internal static IResourceBuilder<ProjectResource> WithKeycloak(
        this IResourceBuilder<ProjectResource> builder,
        IResourceBuilder<KeycloakResource> keycloak)
        => builder
            .WithReference(keycloak)
            .WaitFor(keycloak)
            .WithEnvironment("Keycloak__auth-server-url", keycloak.GetEndpoint("http"));
}
