using InboxHero.AppHost.Kafka;
using InboxHero.Shared.Aspire;

using Microsoft.Extensions.DependencyInjection;

var builder = DistributedApplication.CreateBuilder(args);

#pragma warning disable ASPIRECOSMOSDB001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
var cosmos = builder.AddAzureCosmosDB(ResourceNames.Cosmos)
    .RunAsPreviewEmulator(options =>
    {
        options.WithDataExplorer();
        options.WithDataVolume("inboxHero-cosmosDb");
        options.WithGatewayPort(8081);
    });
#pragma warning restore ASPIRECOSMOSDB001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.

var contactDb = cosmos.AddCosmosDatabase(ResourceNames.ContactManagementDb, ResourceNames.CosmosDatabase.Contacts);

// Register eventing subscriber to create Kafka topics
builder.Eventing.Subscribe<AfterResourcesCreatedEvent>((e, ct) => KafkaTopicLifecycleHook.HandleAsync(e, ct));

var kafka = builder.AddKafka(ResourceNames.Kafka)
    .WithKafkaUI(k => k.WithHostPort(8080))
    .WithEndpoint("tcp", e => e.Port = 9092)
    .WithDataVolume("inboxHero-kafka")
    .WithLifetime(ContainerLifetime.Persistent);

var elasticsearch = builder.AddElasticsearch(ResourceNames.Elasticsearch)
    .WithEndpoint("http", e => e.Port = 9200)
    .WithDataVolume("inboxHero-elasticsearch")
     .WithEnvironment("xpack.security.enabled", "false")
     .WithLifetime(ContainerLifetime.Persistent);

// Kibana (Elasticsearch UI)
var kibana = builder.AddContainer("kibana", "docker.elastic.co/kibana/kibana", "8.14.1")
    .WithReference(elasticsearch)
    .WithEnvironment("ELASTICSEARCH_HOSTS", elasticsearch.GetEndpoint("http"))
    .WithHttpEndpoint(port: 5601, targetPort: 5601, name: "http")
    .WaitFor(elasticsearch)
    .WithLifetime(ContainerLifetime.Persistent)
    .WithParentRelationship(elasticsearch);

// Redis for caching
var redis = builder.AddRedis(ResourceNames.Redis)
    .WithEndpoint("tcp", e => e.Port = 6379)
    .WithDataVolume("inboxHero-redis")
    .WithLifetime(ContainerLifetime.Persistent)
    .WithPersistence(TimeSpan.FromSeconds(10))
    .WithRedisInsight(r => r.WithHostPort(5540));

// SQL Server for EmailTemplateService
var sqlServer = builder.AddSqlServer("sqlserver")
    .WithEndpoint("tcp", e => e.Port = 1433)
    .WithDataVolume("inboxHero-sqlserver")
    .WithLifetime(ContainerLifetime.Persistent);

var emailTemplateDb = sqlServer.AddDatabase(ResourceNames.EmailTemplateDb);

var postgres = builder.AddPostgres("postgres")
    .WithEndpoint("tcp", e => e.Port = 5432)
    .WithPgWeb(p => p.WithHostPort(8082))
    .WithDataVolume("inboxHero-postgres")
    .WithLifetime(ContainerLifetime.Persistent);

var analyticsDb = postgres.AddDatabase(ResourceNames.AnalyticsDb);

// Azure Storage (used by both Azure Functions and EmailTemplateService)
var storage = builder.AddAzureStorage("inboxHero-storage")
                     .RunAsEmulator(e => e
                         .WithDataVolume("inboxHero-azurite")
                         .WithLifetime(ContainerLifetime.Persistent));

var blobs = storage.AddBlobs(ResourceNames.TemplateStorage);

var contactServices = builder.AddProject<Projects.InboxHero_ContactManagementApi>(ResourceNames.Services.ContactManagementService)
    .WithReference(contactDb)
    .WaitFor(contactDb)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.ContactEvents)
    .EnsureTopicExists(kafka, TopicNames.ContactEventsDlq)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch)
    .WithEndpoint("http", e => e.Port = 5100)
    .WithEndpoint("https", e => e.Port = 5101)
    .WithIconName("BookContacts", IconVariant.Filled);

builder.AddAzureFunctionsProject<Projects.InboxHero_AzureFunctions>("inboxhero-azurefunctions")
    .WithHostStorage(storage)
    .WaitFor(storage)
    .WithReference(cosmos)
    .WaitFor(cosmos)
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch)
    .WithEndpoint("http", e => { e.Port = 7071; e.TargetPort = 7071; });

var segmentDb = cosmos.AddCosmosDatabase(ResourceNames.SegmentationDb, ResourceNames.CosmosDatabase.Segmentation);

var segmentationService = builder.AddProject<Projects.InboxHero_SegmentationService>(ResourceNames.Services.SegmentationService)
    .WithReference(segmentDb)
    .WaitFor(segmentDb)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.SegmentEvents)
    .EnsureTopicExists(kafka, TopicNames.SegmentEventsDlq)
    .WithEndpoint("http", e => e.Port = 5102)
    .WithEndpoint("https", e => e.Port = 5103)
    .WithIconName("Filter", IconVariant.Filled);

var emailTemplateService = builder.AddProject<Projects.InboxHero_EmailTemplateService>(ResourceNames.Services.EmailTemplateService)
    .WithReference(emailTemplateDb)
    .WaitFor(emailTemplateDb)
    .WithReference(blobs)
    .WaitFor(blobs)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.TemplateEvents)
    .EnsureTopicExists(kafka, TopicNames.TemplateEventsDlq)
    .WithEndpoint("http", e => e.Port = 5104)
    .WithEndpoint("https", e => e.Port = 5105)
    .WithIconName("ContentView", IconVariant.Filled);

var analyticsService = builder.AddProject<Projects.InboxHero_AnalyticsService>(ResourceNames.Services.AnalyticsService)
    .WithReference(analyticsDb)
    .WaitFor(analyticsDb)
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(redis)
    .WaitFor(redis)
    .EnsureTopicExists(kafka, TopicNames.AnalyticsEvents)
    .EnsureTopicExists(kafka, TopicNames.AnalyticsEventsDlq)
    .EnsureTopicExists(kafka, TopicNames.EmailEvents)
    .WithEndpoint("http", e => e.Port = 5106)
    .WithEndpoint("https", e => e.Port = 5107)
    .WithIconName("ChartMultiple", IconVariant.Filled);

var engagementProjectionService = builder.AddProject<Projects.InboxHero_EngagementProjectionService>(ResourceNames.Services.EngagementProjectionService)
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch)
    .WithReference(analyticsService)
    .WaitFor(analyticsService)
    .EnsureTopicExists(kafka, TopicNames.AnalyticsEvents)
    .EnsureTopicExists(kafka, TopicNames.AnalyticsEventsDlq)
    .WithEndpoint("http", e => e.Port = 5112)
    .WithEndpoint("https", e => e.Port = 5113)
    .WithIconName("ProjectionScreen", IconVariant.Filled);

var campaignService = builder.AddProject<Projects.InboxHero_CampaignService>(ResourceNames.Services.CampaignService)
    .WithReference(sqlServer.AddDatabase(ResourceNames.CampaignDb))
    .WaitFor(sqlServer)
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(redis)
    .WaitFor(redis)
    .WithReference(segmentationService)
    .WithReference(emailTemplateService)
    .EnsureTopicExists(kafka, TopicNames.EmailEvents)
    .WithEndpoint("http", e => e.Port = 5108)
    .WithEndpoint("https", e => e.Port = 5109)
    .WithIconName("Calendar", IconVariant.Filled);

// Mailpit — local SMTP sink for development email testing
var mailpit = builder.AddContainer("mailpit", "axllent/mailpit", "latest")
    .WithHttpEndpoint(port: 8025, targetPort: 8025, name: "http")
    .WithEndpoint(port: 1025, targetPort: 1025, name: "smtp", scheme: "tcp", isProxied: false)
    .WithLifetime(ContainerLifetime.Persistent);

var emailSendingService = builder.AddProject<Projects.InboxHero_EmailSendingService>(ResourceNames.Services.EmailSendingService)
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(redis)
    .WaitFor(redis)
    .WithReference(mailpit.GetEndpoint("smtp"))
    .WaitFor(mailpit)
    .WithEnvironment("Smtp__Host", mailpit.GetEndpoint("smtp").Property(EndpointProperty.Host))
    .WithEnvironment("Smtp__Port", mailpit.GetEndpoint("smtp").Property(EndpointProperty.Port))
    .WithReference(analyticsService)
    .WithEnvironment("TrackingBaseUrl", analyticsService.GetEndpoint("http"))
    .EnsureTopicExists(kafka, TopicNames.EmailEvents)
    .EnsureTopicExists(kafka, TopicNames.EmailEventsDlq)
    .EnsureTopicExists(kafka, TopicNames.EmailDeadLetter)
    .WithEndpoint("http", e => e.Port = 5110)
    .WithEndpoint("https", e => e.Port = 5111)
    .WithIconName("Mail", IconVariant.Filled);

// API Gateway - aggregates all services with YARP and Scalar UI
var apiGateway = builder.AddProject<Projects.InboxHero_ApiGateway>("inboxhero-apigateway")
    .WithReference(contactServices)
    .WithReference(segmentationService)
    .WithReference(emailTemplateService)
    .WithReference(campaignService)
    .WithReference(analyticsService)
    .WaitFor(contactServices)
    .WaitFor(segmentationService)
    .WaitFor(emailTemplateService)
    .WaitFor(campaignService)
    .WaitFor(analyticsService)
    .WithEndpoint("http", e => e.Port = 5000)
    .WithEndpoint("https", e => e.Port = 5001);

builder.AddDevTunnel("inboxhero-gateway")
    .WithReference(apiGateway.GetEndpoint("https"))
    .WithAnonymousAccess();

// Angular Web Frontend
builder.AddJavaScriptApp("inboxhero-web", "../../Web/InboxHero.Web", "start")
    .WithReference(apiGateway)
    .WaitFor(apiGateway)
    .WithHttpEndpoint(targetPort: 4200)
    .WithExternalHttpEndpoints()
    .PublishAsDockerFile();

builder.AddAzureFunctionsProject<Projects.InboxHero_CampaignService_AzureFunctions>("inboxhero-campaignservice-azurefunctions")
    .WithReference(campaignService)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.CampaignEvents)
    .EnsureTopicExists(kafka, TopicNames.CampaignEventsDlq)
    .WithEndpoint("http", e => { e.Port = 7072; e.TargetPort = 7072; });

builder.Build().Run();
