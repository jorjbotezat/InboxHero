namespace InboxHero.AppHost.Topology;

public static class GatewayBuilderExtensions
{
    public static IResourceBuilder<DotnetProjectResource> ConfigureGateway(
        this IResourceBuilder<DotnetProjectResource> apiGateway,
        InfrastructureResources infra,
        BackendServiceResources services) =>
        apiGateway
            .WithExportStorage(infra.Storage.ExportBlobs)
            .WithServiceAndWait(services.ContactManagement)
            .WithServiceAndWait(services.Segmentation)
            .WithServiceAndWait(services.EmailTemplate)
            .WithServiceAndWait(services.Campaign)
            .WithServiceAndWait(services.Journey)
            .WithServiceAndWait(services.Analytics)
            .WithServiceAndWait(services.TenantManagement)
            .WithServiceAndWait(services.TemplateCatalog)
            .WithKeycloakAuth(infra.Keycloak);

    public static IDistributedApplicationBuilder AddGatewayDevTunnel(
        this IDistributedApplicationBuilder builder,
        IResourceBuilder<DotnetProjectResource> apiGateway)
    {
        builder.AddDevTunnel(ResourceNames.GatewayTunnel)
            .WithReference(apiGateway.GetEndpoint("https"))
            .WithAnonymousAccess();

        return builder;
    }
}
