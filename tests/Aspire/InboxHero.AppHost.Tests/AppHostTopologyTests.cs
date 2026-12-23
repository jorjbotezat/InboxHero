namespace InboxHero.AppHost.Tests;

public sealed class AppHostTopologyTests(AppHostModelFixture fixture) : IClassFixture<AppHostModelFixture>
{
    private static readonly string[] AiServices =
    [
        ResourceNames.Services.ContactManagementService,
        ResourceNames.Services.SegmentationService,
        ResourceNames.Services.AnalyticsService
    ];

    private readonly DistributedApplicationModel _model = fixture.Model;

    public static TheoryData<string, string[]> ExpectedResourceWaits => new()
    {
        {
            ResourceNames.Services.ContactManagementService,
            [
                ResourceNames.ContactManagementDb,
                ResourceNames.ContactImportTables,
                ResourceNames.ExportStorage,
                ResourceNames.ContactImportVectorDb,
                ResourceNames.Kafka,
                ResourceNames.Elasticsearch,
                ResourceNames.Redis,
                ResourceNames.Keycloak
            ]
        },
        {
            ResourceNames.Services.SegmentationService,
            [
                ResourceNames.SegmentationDb,
                ResourceNames.SegmentationVectorDb,
                ResourceNames.ExportStorage,
                ResourceNames.Elasticsearch,
                ResourceNames.Kafka,
                ResourceNames.Redis,
                ResourceNames.Keycloak
            ]
        },
        {
            ResourceNames.Services.CampaignService,
            [
                ResourceNames.SqlServer,
                ResourceNames.Kafka,
                ResourceNames.Redis,
                ResourceNames.Keycloak
            ]
        },
        {
            ResourceNames.Services.JourneyService,
            [
                ResourceNames.SqlServer,
                ResourceNames.Kafka,
                ResourceNames.Redis,
                ResourceNames.Keycloak
            ]
        },
        {
            ResourceNames.Services.EmailTemplateService,
            [
                ResourceNames.EmailTemplateDb,
                ResourceNames.TemplateStorage,
                ResourceNames.Kafka,
                ResourceNames.Keycloak
            ]
        },
        {
            ResourceNames.Services.AnalyticsService,
            [
                ResourceNames.AnalyticsDb,
                ResourceNames.ExportStorage,
                ResourceNames.Kafka,
                ResourceNames.Redis,
                ResourceNames.Keycloak
            ]
        },
        {
            ResourceNames.Services.EngagementProjectionService,
            [
                ResourceNames.Kafka,
                ResourceNames.Elasticsearch,
                ResourceNames.Services.AnalyticsService
            ]
        },
        {
            ResourceNames.Services.EmailSendingService,
            [
                ResourceNames.Kafka,
                ResourceNames.Redis,
                ResourceNames.AppConfiguration,
                ResourceNames.Mailpit
            ]
        },
        {
            ResourceNames.Services.TenantManagementService,
            [
                ResourceNames.TenantManagementDb,
                ResourceNames.Keycloak
            ]
        },
        {
            ResourceNames.Services.TemplateCatalogService,
            [
                ResourceNames.TemplateCatalogDb,
                ResourceNames.TemplateCatalogStorage,
                ResourceNames.Keycloak
            ]
        },
        {
            ResourceNames.Services.AzureFunctions,
            [
                ResourceNames.Storage,
                ResourceNames.Cosmos,
                ResourceNames.Kafka,
                ResourceNames.Elasticsearch,
                ResourceNames.Services.AnalyticsService,
                ResourceNames.Services.ContactManagementService
            ]
        },
        {
            ResourceNames.Services.ApiGateway,
            [
                ResourceNames.ExportStorage,
                ResourceNames.Services.ContactManagementService,
                ResourceNames.Services.SegmentationService,
                ResourceNames.Services.EmailTemplateService,
                ResourceNames.Services.CampaignService,
                ResourceNames.Services.JourneyService,
                ResourceNames.Services.AnalyticsService,
                ResourceNames.Services.TenantManagementService,
                ResourceNames.Services.TemplateCatalogService,
                ResourceNames.Keycloak
            ]
        },
        {
            ResourceNames.Web,
            [ResourceNames.Services.ApiGateway]
        },
        {
            ResourceNames.Kibana,
            [ResourceNames.Elasticsearch]
        }
    };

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
            ResourceNames.JourneyDb,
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
            ResourceNames.Services.JourneyService,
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
    [InlineData(ResourceNames.Services.JourneyService, 5118, 5119)]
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
        functionsHttp.Port.Should().Be(7071);
        functionsHttp.TargetPort.Should().Be(7071);

        var webHttp = GetResource(ResourceNames.Web)
            .Annotations.OfType<EndpointAnnotation>()
            .Single(e => e.Name == "http");
        webHttp.Port.Should().Be(4200);
        webHttp.TargetPort.Should().Be(4201);

        var eventCatalog = GetResource(ResourceNames.EventCatalog);
        var catalogHttp = eventCatalog.Annotations.OfType<EndpointAnnotation>()
            .Single(e => e.Name == "http");
        catalogHttp.Port.Should().Be(3000);
        eventCatalog.Annotations.OfType<ExplicitStartupAnnotation>().Should().ContainSingle();
    }

    [Theory]
    [InlineData(ResourceNames.Services.ContactManagementService, TopicNames.ContactEvents, TopicNames.ContactEventsDlq, TopicNames.ContactImportEvents, TopicNames.ContactImportEventsDlq)]
    [InlineData(ResourceNames.Services.SegmentationService, TopicNames.SegmentEvents, TopicNames.SegmentEventsDlq)]
    [InlineData(ResourceNames.Services.EmailTemplateService, TopicNames.TemplateEvents, TopicNames.TemplateEventsDlq)]
    [InlineData(ResourceNames.Services.AnalyticsService, TopicNames.AnalyticsEvents, TopicNames.AnalyticsEventsDlq, TopicNames.EmailEvents)]
    [InlineData(ResourceNames.Services.EngagementProjectionService, TopicNames.AnalyticsEvents, TopicNames.AnalyticsEventsDlq, TopicNames.EmailEvents, TopicNames.EmailEventsDlq)]
    [InlineData(ResourceNames.Services.CampaignService, TopicNames.CampaignEvents, TopicNames.CampaignEventsDlq, TopicNames.EmailEvents)]
    [InlineData(ResourceNames.Services.JourneyService, TopicNames.JourneyEvents, TopicNames.JourneyEventsDlq, TopicNames.ContactEvents, TopicNames.CampaignEvents, TopicNames.EmailEvents, TopicNames.AnalyticsEvents)]
    [InlineData(ResourceNames.Services.EmailSendingService, TopicNames.EmailEvents, TopicNames.EmailEventsDlq, TopicNames.EmailDeadLetter, TopicNames.JourneyEvents)]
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
        foreach (var aiService in AiServices)
        {
            var env = await TestEnvironmentHelper.EvaluateEnvironmentAsync(GetResource(aiService));
            env["Gemini__ApiKey"].Should().BeOfType<ParameterResource>()
                .Which.Name.Should().Be("gemini-api-key");
            env["Gemini__Model"].Should().Be(InboxHero.AppHost.Extensions.ResourceBuilderExtensions.DefaultGeminiModel);
        }

        var gatewayEnv = await TestEnvironmentHelper.EvaluateEnvironmentAsync(GetResource(ResourceNames.Services.ApiGateway));
        gatewayEnv["Cors__AllowedOrigins"].Should().BeAssignableTo<IManifestExpressionProvider>()
            .Which.ValueExpression.Should().Contain(ResourceNames.Web).And.Contain("http");
        AssertEndpointReference(gatewayEnv["Keycloak__auth-server-url"], ResourceNames.Keycloak, "http");

        var tenantEnv = await TestEnvironmentHelper.EvaluateEnvironmentAsync(GetResource(ResourceNames.Services.TenantManagementService));
        tenantEnv["TenantManagement__FrontendBaseUrl"].Should().BeAssignableTo<IManifestExpressionProvider>()
            .Which.ValueExpression.Should().Contain(ResourceNames.Web).And.Contain("http");
        tenantEnv["KeycloakAdmin__Credentials__Secret"].Should().BeOfType<ParameterResource>()
            .Which.Name.Should().Be("keycloak-admin-client-secret");
        AssertEndpointReference(tenantEnv["KeycloakAdmin__AuthServerUrl"], ResourceNames.Keycloak, "http");
        AssertEndpointReference(tenantEnv["Keycloak__auth-server-url"], ResourceNames.Keycloak, "http");

        var emailSendingEnv = await TestEnvironmentHelper.EvaluateEnvironmentAsync(GetResource(ResourceNames.Services.EmailSendingService));
        emailSendingEnv["TrackingBaseUrl"].Should().BeAssignableTo<IManifestExpressionProvider>()
            .Which.ValueExpression.Should().Contain(ResourceNames.Services.AnalyticsService).And.Contain("http");
        AssertEndpointProperty(emailSendingEnv["Smtp__Host"], ResourceNames.Mailpit, "smtp", EndpointProperty.Host);
        AssertEndpointProperty(emailSendingEnv["Smtp__Port"], ResourceNames.Mailpit, "smtp", EndpointProperty.Port);
    }

    [Theory]
    [MemberData(nameof(ExpectedResourceWaits))]
    public void Resources_HaveExpectedWaitAnnotations(string resourceName, string[] expectedWaitTargets) =>
        GetWaitTargets(resourceName).Should().Contain(expectedWaitTargets);

    [Fact]
    public void CampaignService_WaitsForSqlServerRatherThanDatabaseResource() =>
        GetWaitTargets(ResourceNames.Services.CampaignService)
            .Should().Contain(ResourceNames.SqlServer)
            .And.NotContain(ResourceNames.CampaignDb);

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
        [.. GetResource(resourceName)
            .Annotations.OfType<WaitAnnotation>()
            .Select(w => w.Resource.Name)];

    private string[] GetCommandNames(string resourceName) =>
        [.. GetResource(resourceName)
            .Annotations.OfType<ResourceCommandAnnotation>()
            .Select(c => c.Name)];

    private static void AssertEndpointReference(object value, string expectedResourceName, string expectedEndpointName)
    {
        var endpoint = value.Should().BeOfType<EndpointReference>().Subject;
        endpoint.Resource.Name.Should().Be(expectedResourceName);
        endpoint.EndpointName.Should().Be(expectedEndpointName);
    }

    private static void AssertEndpointProperty(
        object value,
        string expectedResourceName,
        string expectedEndpointName,
        EndpointProperty expectedProperty)
    {
        var expr = value.Should().BeOfType<EndpointReferenceExpression>().Subject;
        expr.Endpoint.Resource.Name.Should().Be(expectedResourceName);
        expr.Endpoint.EndpointName.Should().Be(expectedEndpointName);
        expr.Property.Should().Be(expectedProperty);
    }
}
