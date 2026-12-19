namespace InboxHero.AppHost.Tests;

public sealed class AppHostTopologyTests(AppHostModelFixture fixture) : IClassFixture<AppHostModelFixture>
{
    private readonly DistributedApplicationModel _model = fixture.Model;

    [Fact]
    public void Model_ContainsAllExpectedInfrastructureAndDatabaseResources()
    {
        var names = _model.Resources.Select(r => r.Name).ToHashSet(StringComparer.Ordinal);

        names.Should().Contain([
            ResourceNames.Cosmos,
            ResourceNames.ContactManagementDb,
            ResourceNames.SegmentationDb,
            ResourceNames.SqlServer,
            ResourceNames.EmailTemplateDb,
            ResourceNames.CampaignDb,
            ResourceNames.TenantManagementDb,
            ResourceNames.Postgres,
            ResourceNames.AnalyticsDb,
            ResourceNames.TemplateCatalogDb,
            ResourceNames.ContactImportVectorDb,
            ResourceNames.SegmentationVectorDb,
            ResourceNames.Storage,
            ResourceNames.TemplateStorage,
            ResourceNames.TemplateCatalogStorage,
            ResourceNames.ExportStorage,
            ResourceNames.ContactImportTables,
            ResourceNames.Kafka,
            ResourceNames.Elasticsearch,
            ResourceNames.Kibana,
            ResourceNames.Redis,
            ResourceNames.Keycloak,
            ResourceNames.AppConfiguration,
            ResourceNames.Mailpit,
            "keycloak-admin-client-secret",
            "gemini-api-key"
        ]);
    }

    [Fact]
    public void Model_ContainsAllExpectedServiceFrontendAndTunnelResources()
    {
        var names = _model.Resources.Select(r => r.Name).ToHashSet(StringComparer.Ordinal);

        names.Should().Contain([
            ResourceNames.Services.ContactManagementService,
            ResourceNames.Services.SegmentationService,
            ResourceNames.Services.EmailTemplateService,
            ResourceNames.Services.AnalyticsService,
            ResourceNames.Services.CampaignService,
            ResourceNames.Services.EmailSendingService,
            ResourceNames.Services.EngagementProjectionService,
            ResourceNames.Services.TenantManagementService,
            ResourceNames.Services.TemplateCatalogService,
            ResourceNames.Services.AzureFunctions,
            ResourceNames.Services.ApiGateway,
            ResourceNames.Web,
            ResourceNames.EventCatalog,
            ResourceNames.GatewayTunnel
        ]);
    }

    [Theory]
    [InlineData(ResourceNames.Services.ApiGateway, 5000, 5001)]
    [InlineData(ResourceNames.Services.ContactManagementService, 5100, 5101)]
    [InlineData(ResourceNames.Services.SegmentationService, 5102, 5103)]
    [InlineData(ResourceNames.Services.EmailTemplateService, 5104, 5105)]
    [InlineData(ResourceNames.Services.AnalyticsService, 5106, 5107)]
    [InlineData(ResourceNames.Services.CampaignService, 5108, 5109)]
    [InlineData(ResourceNames.Services.EmailSendingService, 5110, 5111)]
    [InlineData(ResourceNames.Services.EngagementProjectionService, 5112, 5113)]
    [InlineData(ResourceNames.Services.TenantManagementService, 5114, 5115)]
    [InlineData(ResourceNames.Services.TemplateCatalogService, 5116, 5117)]
    public void BackendServices_HaveExpectedHttpAndHttpsPorts(string resourceName, int expectedHttpPort, int expectedHttpsPort)
    {
        var resource = GetResource(resourceName);
        var endpoints = resource.Annotations.OfType<EndpointAnnotation>().ToDictionary(e => e.Name, StringComparer.Ordinal);

        endpoints.Should().ContainKey("http");
        endpoints["http"].Port.Should().Be(expectedHttpPort);
        endpoints.Should().ContainKey("https");
        endpoints["https"].Port.Should().Be(expectedHttpsPort);
    }

    [Fact]
    public void FunctionsFrontendAndDocs_HaveExpectedEndpointsAndExplicitStartup()
    {
        var functionsHttp = GetResource(ResourceNames.Services.AzureFunctions)
            .Annotations.OfType<EndpointAnnotation>()
            .Single(e => e.Name == "http");
        functionsHttp.Port.Should().Be(ServicePorts.AzureFunctionsHttp);
        functionsHttp.TargetPort.Should().Be(ServicePorts.AzureFunctionsHttp);

        var webHttp = GetResource(ResourceNames.Web)
            .Annotations.OfType<EndpointAnnotation>()
            .Single(e => e.Name == "http");
        webHttp.Port.Should().Be(ServicePorts.WebHttp);
        webHttp.TargetPort.Should().Be(ServicePorts.WebTargetHttp);

        var eventCatalog = GetResource(ResourceNames.EventCatalog);
        var catalogHttp = eventCatalog.Annotations.OfType<EndpointAnnotation>()
            .Single(e => e.Name == "http");
        catalogHttp.Port.Should().Be(ServicePorts.EventCatalogHttp);
        eventCatalog.Annotations.OfType<ExplicitStartupAnnotation>().Should().ContainSingle();
    }

    [Theory]
    [InlineData(ResourceNames.Services.ContactManagementService, TopicNames.ContactEvents, TopicNames.ContactEventsDlq, TopicNames.ContactImportEvents, TopicNames.ContactImportEventsDlq)]
    [InlineData(ResourceNames.Services.SegmentationService, TopicNames.SegmentEvents, TopicNames.SegmentEventsDlq)]
    [InlineData(ResourceNames.Services.EmailTemplateService, TopicNames.TemplateEvents, TopicNames.TemplateEventsDlq)]
    [InlineData(ResourceNames.Services.AnalyticsService, TopicNames.AnalyticsEvents, TopicNames.AnalyticsEventsDlq, TopicNames.EmailEvents)]
    [InlineData(ResourceNames.Services.EngagementProjectionService, TopicNames.AnalyticsEvents, TopicNames.AnalyticsEventsDlq, TopicNames.EmailEvents, TopicNames.EmailEventsDlq)]
    [InlineData(ResourceNames.Services.CampaignService, TopicNames.CampaignEvents, TopicNames.CampaignEventsDlq, TopicNames.EmailEvents)]
    [InlineData(ResourceNames.Services.EmailSendingService, TopicNames.EmailEvents, TopicNames.EmailEventsDlq, TopicNames.EmailDeadLetter)]
    public void MessagingServices_DeclareExpectedKafkaTopics(string resourceName, params string[] expectedTopics)
    {
        var resource = GetResource(resourceName);
        var topics = resource.Annotations
            .OfType<KafkaTopicRequestAnnotation>()
            .Select(t => t.TopicName)
            .ToArray();

        topics.Should().BeEquivalentTo(expectedTopics);
    }

    [Fact]
    public async Task Services_HaveExpectedEnvironmentVariables()
    {
        foreach (var aiService in new[]
        {
            ResourceNames.Services.ContactManagementService,
            ResourceNames.Services.SegmentationService,
            ResourceNames.Services.AnalyticsService
        })
        {
            var env = await TestEnvironmentHelper.EvaluateEnvironmentAsync(GetResource(aiService));
            env.Should().ContainKey("Gemini__ApiKey");
            env["Gemini__Model"].Should().Be("gemini-3.8-flash");
        }

        var gatewayEnv = await TestEnvironmentHelper.EvaluateEnvironmentAsync(GetResource(ResourceNames.Services.ApiGateway));
        gatewayEnv.Should().ContainKey("Cors__AllowedOrigins");
        gatewayEnv.Should().ContainKey("Keycloak__auth-server-url");

        var tenantEnv = await TestEnvironmentHelper.EvaluateEnvironmentAsync(GetResource(ResourceNames.Services.TenantManagementService));
        tenantEnv.Should().ContainKey("TenantManagement__FrontendBaseUrl");
        tenantEnv.Should().ContainKey("KeycloakAdmin__Credentials__Secret");
        tenantEnv.Should().ContainKey("KeycloakAdmin__AuthServerUrl");
        tenantEnv.Should().ContainKey("Keycloak__auth-server-url");

        var emailSendingEnv = await TestEnvironmentHelper.EvaluateEnvironmentAsync(GetResource(ResourceNames.Services.EmailSendingService));
        emailSendingEnv.Should().ContainKey("TrackingBaseUrl");
        emailSendingEnv.Should().ContainKey("Smtp__Host");
        emailSendingEnv.Should().ContainKey("Smtp__Port");
    }

    [Fact]
    public void Resources_HaveExpectedWaitAnnotations()
    {
        GetWaitTargets(ResourceNames.Services.ContactManagementService)
            .Should().Contain([ResourceNames.Redis, ResourceNames.Kafka, ResourceNames.Elasticsearch, ResourceNames.ContactManagementDb]);

        GetWaitTargets(ResourceNames.Services.SegmentationService)
            .Should().Contain([ResourceNames.Redis, ResourceNames.Kafka, ResourceNames.Elasticsearch, ResourceNames.SegmentationDb]);

        GetWaitTargets(ResourceNames.Services.ApiGateway)
            .Should().Contain([
                ResourceNames.ExportStorage,
                ResourceNames.Services.ContactManagementService,
                ResourceNames.Services.SegmentationService,
                ResourceNames.Services.EmailTemplateService,
                ResourceNames.Services.CampaignService,
                ResourceNames.Services.AnalyticsService,
                ResourceNames.Services.TenantManagementService,
                ResourceNames.Services.TemplateCatalogService
            ]);

        GetWaitTargets(ResourceNames.Services.AzureFunctions)
            .Should().Contain([
                ResourceNames.Storage,
                ResourceNames.Cosmos,
                ResourceNames.Kafka,
                ResourceNames.Elasticsearch,
                ResourceNames.Services.AnalyticsService,
                ResourceNames.Services.ContactManagementService
            ]);

        GetWaitTargets(ResourceNames.Web)
            .Should().Contain(ResourceNames.Services.ApiGateway);
    }

    [Fact]
    public void DevelopmentEnvironment_RegistersSeedAndCatalogCommands()
    {
        GetCommandNames(ResourceNames.Services.TenantManagementService)
            .Should().Contain("seed-demo-tenant-flow");

        GetCommandNames(ResourceNames.Services.ContactManagementService)
            .Should().Contain("seed-tenant-contacts");

        GetCommandNames(ResourceNames.Services.SegmentationService)
            .Should().Contain("seed-tenant-segments");

        GetResource(ResourceNames.Services.TemplateCatalogService)
            .Annotations.OfType<ResourceCommandAnnotation>()
            .Should().Contain(c => c.DisplayName == "Populate Template Catalog");
    }

    private IResource GetResource(string name) =>
        _model.Resources.Single(r => r.Name == name);

    private string[] GetWaitTargets(string resourceName) =>
        GetResource(resourceName)
            .Annotations.OfType<WaitAnnotation>()
            .Select(w => w.Resource.Name)
            .ToArray();

    private string[] GetCommandNames(string resourceName) =>
        GetResource(resourceName)
            .Annotations.OfType<ResourceCommandAnnotation>()
            .Select(c => c.Name)
            .ToArray();
}
