namespace InboxHero.AppHost.Topology;

public sealed record BackendServiceResources(
    IResourceBuilder<DotnetProjectResource> ContactManagement,
    IResourceBuilder<DotnetProjectResource> Segmentation,
    IResourceBuilder<DotnetProjectResource> EmailTemplate,
    IResourceBuilder<DotnetProjectResource> Campaign,
    IResourceBuilder<DotnetProjectResource> Journey,
    IResourceBuilder<DotnetProjectResource> Analytics,
    IResourceBuilder<DotnetProjectResource> EmailSending,
    IResourceBuilder<DotnetProjectResource> EngagementProjection,
    IResourceBuilder<DotnetProjectResource> TenantManagement,
    IResourceBuilder<DotnetProjectResource> TemplateCatalog,
    IResourceBuilder<AzureFunctionsProjectResource> AzureFunctions,
    IResourceBuilder<DotnetProjectResource> ApiGateway);
