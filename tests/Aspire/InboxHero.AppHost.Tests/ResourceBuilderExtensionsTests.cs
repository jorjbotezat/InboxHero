namespace InboxHero.AppHost.Tests;

public sealed class ResourceBuilderExtensionsTests
{
    private static readonly string[] ExpectedKafkaTopics = ["topic-a", "topic-b"];
    [Theory]
    [InlineData(null, InboxHero.AppHost.Extensions.ResourceBuilderExtensions.DefaultGeminiModel)]
    [InlineData("", InboxHero.AppHost.Extensions.ResourceBuilderExtensions.DefaultGeminiModel)]
    [InlineData("   ", InboxHero.AppHost.Extensions.ResourceBuilderExtensions.DefaultGeminiModel)]
    [InlineData("gemini-2.5-pro", "gemini-2.5-pro")]
    public async Task WithGeminiAi_ResolvesExpectedModel(string? configuredModel, string expectedModel)
    {
        var builder = DistributedApplication.CreateBuilder();
        var apiKey = builder.AddParameter("gemini-api-key", secret: true);
        var container = builder.AddContainer("test-service", "alpine")
            .WithGeminiAi(apiKey, configuredModel);

        var env = await TestEnvironmentHelper.EvaluateEnvironmentAsync(container.Resource);

        env["Gemini__ApiKey"].Should().BeOfType<ParameterResource>()
            .Which.Name.Should().Be("gemini-api-key");
        env["Gemini__Model"].Should().Be(expectedModel);
    }

    [Fact]
    public async Task WithFrontendCors_SetsCorsAllowedOrigins()
    {
        var builder = DistributedApplication.CreateBuilder();
        var frontend = builder.AddContainer("web", "alpine")
            .WithHttpEndpoint(port: 4200, targetPort: 4201, name: "http");
        var gateway = builder.AddContainer("gateway", "alpine")
            .WithFrontendCors(frontend);

        var env = await TestEnvironmentHelper.EvaluateEnvironmentAsync(gateway.Resource);

        env["Cors__AllowedOrigins"].Should().BeAssignableTo<IManifestExpressionProvider>()
            .Which.ValueExpression.Should().Contain("web").And.Contain("http");
    }

    [Fact]
    public void WithFrontendCors_ThrowsWhenEndpointNameIsWhitespace()
    {
        var builder = DistributedApplication.CreateBuilder();
        var frontend = builder.AddContainer("web", "alpine");
        var gateway = builder.AddContainer("gateway", "alpine");

        var act = () => gateway.WithFrontendCors(frontend, " ");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task WithFrontendBaseUrl_SetsTenantManagementFrontendBaseUrl()
    {
        var builder = DistributedApplication.CreateBuilder();
        var frontend = builder.AddContainer("web", "alpine")
            .WithHttpEndpoint(port: 4200, targetPort: 4201, name: "http");
        var service = builder.AddContainer("tenant", "alpine")
            .WithFrontendBaseUrl(frontend);

        var env = await TestEnvironmentHelper.EvaluateEnvironmentAsync(service.Resource);

        env["TenantManagement__FrontendBaseUrl"].Should().BeAssignableTo<IManifestExpressionProvider>()
            .Which.ValueExpression.Should().Contain("web").And.Contain("http");
    }

    [Fact]
    public void WithFrontendBaseUrl_ThrowsWhenEndpointNameIsWhitespace()
    {
        var builder = DistributedApplication.CreateBuilder();
        var frontend = builder.AddContainer("web", "alpine");
        var service = builder.AddContainer("tenant", "alpine");

        var act = () => service.WithFrontendBaseUrl(frontend, "");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task WithSmtp_ConfiguresWaitAndSmtpEnvironmentVariables()
    {
        var builder = DistributedApplication.CreateBuilder();
        var smtp = builder.AddContainer("smtp-sink", "axllent/mailpit")
            .WithEndpoint(port: 1025, targetPort: 1025, name: "smtp", scheme: "tcp");
        var sender = builder.AddContainer("sender", "alpine")
            .WithSmtp(smtp);

        var env = await TestEnvironmentHelper.EvaluateEnvironmentAsync(sender.Resource);

        sender.Resource.Annotations.OfType<WaitAnnotation>()
            .Should().Contain(w => ReferenceEquals(w.Resource, smtp.Resource));

        var smtpHost = env["Smtp__Host"].Should().BeOfType<EndpointReferenceExpression>().Subject;
        smtpHost.Endpoint.Resource.Name.Should().Be("smtp-sink");
        smtpHost.Endpoint.EndpointName.Should().Be("smtp");
        smtpHost.Property.Should().Be(EndpointProperty.Host);

        var smtpPort = env["Smtp__Port"].Should().BeOfType<EndpointReferenceExpression>().Subject;
        smtpPort.Endpoint.Resource.Name.Should().Be("smtp-sink");
        smtpPort.Endpoint.EndpointName.Should().Be("smtp");
        smtpPort.Property.Should().Be(EndpointProperty.Port);
    }

    [Fact]
    public void WithSmtp_ThrowsWhenEndpointNameIsWhitespace()
    {
        var builder = DistributedApplication.CreateBuilder();
        var smtp = builder.AddContainer("smtp-sink", "axllent/mailpit");
        var sender = builder.AddContainer("sender", "alpine");

        var act = () => sender.WithSmtp(smtp, " ");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void WithKafka_AddsReferenceWaitAndTopicAnnotations()
    {
        var builder = DistributedApplication.CreateBuilder();
        var kafka = builder.AddKafka("kafka");
        var service = builder.AddContainer("worker", "alpine")
            .WithKafka(kafka, "topic-a", "topic-b");

        service.Resource.Annotations.OfType<WaitAnnotation>()
            .Should().Contain(w => ReferenceEquals(w.Resource, kafka.Resource));

        var topics = service.Resource.Annotations
            .OfType<KafkaTopicRequestAnnotation>()
            .Select(t => t.TopicName)
            .ToArray();

        topics.Should().BeEquivalentTo(ExpectedKafkaTopics);
    }

    [Fact]
    public void WithKafka_WithNoTopics_StillAddsReferenceAndWait()
    {
        var builder = DistributedApplication.CreateBuilder();
        var kafka = builder.AddKafka("kafka");
        var service = builder.AddContainer("worker", "alpine")
            .WithKafka(kafka);

        service.Resource.Annotations.OfType<WaitAnnotation>()
            .Should().Contain(w => ReferenceEquals(w.Resource, kafka.Resource));
        service.Resource.Annotations.OfType<KafkaTopicRequestAnnotation>()
            .Should().BeEmpty();
    }

    [Fact]
    public void AddInboxHeroService_ConfiguresPortsDisplayOrderAndOptionalIcon()
    {
        var builder = DistributedApplication.CreateBuilder(new DistributedApplicationOptions
        {
            ProjectDirectory = FindAppHostDirectory()
        });
        var baseline = builder.AddDotnetProject(
            "svc-baseline",
            "../../Services/InboxHero.ApiGateway/InboxHero.ApiGateway.csproj");
        var withIcon = builder.AddInboxHeroService(
            "svc-icon",
            "InboxHero.ContactManagementApi",
            new ServicePortPair(5100, 5101),
            80,
            "BookContacts");
        var withoutIcon = builder.AddInboxHeroService(
            "svc-no-icon",
            "InboxHero.ApiGateway",
            new ServicePortPair(5000, 5001),
            90);

        withIcon.Resource.Annotations.OfType<EndpointAnnotation>()
            .Select(e => (e.Name, e.Port))
            .Should().Contain(("http", 5100)).And.Contain(("https", 5101));

        withoutIcon.Resource.Annotations.OfType<EndpointAnnotation>()
            .Select(e => (e.Name, e.Port))
            .Should().Contain(("http", 5000)).And.Contain(("https", 5001));

#pragma warning disable ASPIRERESOURCETRAITS001
        withIcon.Resource.Annotations.OfType<DisplayOrderAnnotation>()
            .Should().ContainSingle().Which.Order.Should().Be(80);
        withoutIcon.Resource.Annotations.OfType<DisplayOrderAnnotation>()
            .Should().ContainSingle().Which.Order.Should().Be(90);
#pragma warning restore ASPIRERESOURCETRAITS001

        var baselineIcons = baseline.Resource.Annotations.OfType<ResourceIconAnnotation>()
            .Select(a => a.IconName)
            .ToArray();

        withIcon.Resource.Annotations.OfType<ResourceIconAnnotation>()
            .Should().Contain(a => a.IconName == "BookContacts");
        withoutIcon.Resource.Annotations.OfType<ResourceIconAnnotation>()
            .Select(a => a.IconName)
            .Should().Equal(baselineIcons)
            .And.NotContain("BookContacts");
    }

    [Fact]
    public void ResourceNames_ExposesAllExpectedConstantsAndTenantIndexValidation()
    {
        ResourceNames.Kibana.Should().Be("kibana");
        ResourceNames.Mailpit.Should().Be("mailpit");
        ResourceNames.SqlServer.Should().Be("sqlserver");
        ResourceNames.Postgres.Should().Be("postgres");
        ResourceNames.Storage.Should().Be("inboxHero-storage");
        ResourceNames.GatewayTunnel.Should().Be("inboxhero-gateway");
        ResourceNames.Web.Should().Be("inboxhero-web");
        ResourceNames.EventCatalog.Should().Be("eventcatalog");
        ResourceNames.Services.ApiGateway.Should().Be("inboxhero-apigateway");
        ResourceNames.Services.AzureFunctions.Should().Be("inboxhero-azurefunctions");

        var tenantId = Guid.NewGuid();
        ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(tenantId)
            .Should().Be($"contacts-{tenantId:N}");

        var act = () => ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(Guid.Empty);
        act.Should().Throw<ArgumentException>();
    }

    private static string FindAppHostDirectory()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "src", "Aspire", "InboxHero.AppHost");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate src/Aspire/InboxHero.AppHost from test base directory.");
    }
}
