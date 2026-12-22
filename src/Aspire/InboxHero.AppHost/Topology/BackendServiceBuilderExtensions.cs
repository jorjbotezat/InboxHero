namespace InboxHero.AppHost.Topology;

public static class BackendServiceBuilderExtensions
{
    public static BackendServiceResources AddBackendServices(this IDistributedApplicationBuilder builder)
    {
        var (contactManagement, segmentation, emailTemplate, campaign, journey, templateCatalog) = AddCoreDomainServices(builder);
        var (analytics, emailSending, engagementProjection, tenantManagement, azureFunctions, apiGateway) =
            AddDeliveryAndPlatformServices(builder);

        return new BackendServiceResources(
            contactManagement,
            segmentation,
            emailTemplate,
            campaign,
            journey,
            analytics,
            emailSending,
            engagementProjection,
            tenantManagement,
            templateCatalog,
            azureFunctions,
            apiGateway);
    }

    public static IResourceBuilder<AzureFunctionsProjectResource> ConfigureFunctions(
        this IResourceBuilder<AzureFunctionsProjectResource> azureFunctions,
        InfrastructureResources infra,
        BackendServiceResources services) =>
        azureFunctions
            .WithHostStorage(infra.Storage.Account)
            .WaitFor(infra.Storage.Account)
            .WithReferenceAndWait(infra.Databases.Cosmos)
            .WithReferenceAndWait(infra.Messaging.Kafka)
            .WithReferenceAndWait(infra.Elasticsearch)
            .WithServiceAndWait(services.Analytics)
            .WithServiceAndWait(services.ContactManagement);

    public static IDistributedApplicationBuilder AddSeedCommands(
        this IDistributedApplicationBuilder builder,
        BackendServiceResources services)
    {
        builder.AddSeedGrpcClients(services.TenantManagement, services.ContactManagement, services.Segmentation);
        services.TenantManagement.AddTenantManagementSeedCommands();
        services.ContactManagement.AddContactSeedCommands();
        services.Segmentation.AddSegmentationSeedCommands();
        return builder;
    }

    private static (
        IResourceBuilder<DotnetProjectResource> ContactManagement,
        IResourceBuilder<DotnetProjectResource> Segmentation,
        IResourceBuilder<DotnetProjectResource> EmailTemplate,
        IResourceBuilder<DotnetProjectResource> Campaign,
        IResourceBuilder<DotnetProjectResource> Journey,
        IResourceBuilder<DotnetProjectResource> TemplateCatalog) AddCoreDomainServices(IDistributedApplicationBuilder builder)
    {
        var contactManagement = builder.AddInboxHeroService(
            ResourceNames.Services.ContactManagementService, "InboxHero.ContactManagementApi", ServicePorts.ContactManagement, 80, "BookContacts");
        var segmentation = builder.AddInboxHeroService(
            ResourceNames.Services.SegmentationService, "InboxHero.SegmentationService", ServicePorts.Segmentation, 75, "Filter");
        var emailTemplate = builder.AddInboxHeroService(
            ResourceNames.Services.EmailTemplateService, "InboxHero.EmailTemplateService", ServicePorts.EmailTemplate, 65, "ContentView");
        var campaign = builder.AddInboxHeroService(
            ResourceNames.Services.CampaignService, "InboxHero.CampaignService", ServicePorts.Campaign, 70, "Calendar");
        var journey = builder.AddInboxHeroService(
            ResourceNames.Services.JourneyService, "InboxHero.JourneyService", ServicePorts.Journey, 68, "Flowchart");
        var templateCatalog = builder.AddInboxHeroService(
            ResourceNames.Services.TemplateCatalogService, "InboxHero.TemplateCatalogService", ServicePorts.TemplateCatalog, 60, "BookContacts");

        return (contactManagement, segmentation, emailTemplate, campaign, journey, templateCatalog);
    }

    private static (
        IResourceBuilder<DotnetProjectResource> Analytics,
        IResourceBuilder<DotnetProjectResource> EmailSending,
        IResourceBuilder<DotnetProjectResource> EngagementProjection,
        IResourceBuilder<DotnetProjectResource> TenantManagement,
        IResourceBuilder<AzureFunctionsProjectResource> AzureFunctions,
        IResourceBuilder<DotnetProjectResource> ApiGateway) AddDeliveryAndPlatformServices(IDistributedApplicationBuilder builder)
    {
        var analytics = builder.AddInboxHeroService(
            ResourceNames.Services.AnalyticsService, "InboxHero.AnalyticsService", ServicePorts.Analytics, 50, "ChartMultiple");
        var emailSending = builder.AddInboxHeroService(
            ResourceNames.Services.EmailSendingService, "InboxHero.EmailSendingService", ServicePorts.EmailSending, 55, "Mail");
        var engagementProjection = builder.AddInboxHeroService(
            ResourceNames.Services.EngagementProjectionService, "InboxHero.EngagementProjectionService", ServicePorts.EngagementProjection, 45, "ProjectionScreen");
        var tenantManagement = builder.AddInboxHeroService(
            ResourceNames.Services.TenantManagementService, "InboxHero.TenantManagementService", ServicePorts.TenantManagement, 40, "PeopleTeam");
        var azureFunctions = builder.AddAzureFunctionsProject<Projects.InboxHero_AzureFunctions>(ResourceNames.Services.AzureFunctions)
            .WithDashboardOrder(35)
            .WithEndpoint("http", e =>
            {
                e.Port = ServicePorts.AzureFunctionsHttp;
                e.TargetPort = ServicePorts.AzureFunctionsHttp;
            });
        var apiGateway = builder.AddInboxHeroService(
            ResourceNames.Services.ApiGateway, "InboxHero.ApiGateway", ServicePorts.ApiGateway, 90);

        return (analytics, emailSending, engagementProjection, tenantManagement, azureFunctions, apiGateway);
    }
}
