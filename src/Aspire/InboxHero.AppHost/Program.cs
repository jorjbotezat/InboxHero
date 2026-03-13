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
    .WithEndpoint(port: 9092, targetPort: 9092, name: "tcp")
    .WithDataVolume("inboxHero-kafka")
    .WithLifetime(ContainerLifetime.Persistent);

var elasticsearch = builder.AddElasticsearch(ResourceNames.Elasticsearch)
    .WithEndpoint(port: 9200, targetPort: 9200, name: "http")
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
    .WithEndpoint(port: 6379, targetPort: 6379, name: "tcp")
    .WithDataVolume("inboxHero-redis")
    .WithLifetime(ContainerLifetime.Persistent)
    .WithPersistence(TimeSpan.FromSeconds(10))
    .WithRedisInsight(r => r.WithHostPort(5540));

// SQL Server for EmailTemplateService
var sqlServer = builder.AddSqlServer("sqlserver")
    .WithEndpoint(port: 1433, targetPort: 1433, name: "tcp")
    .WithDataVolume("inboxHero-sqlserver")
    .WithLifetime(ContainerLifetime.Persistent);

var emailTemplateDb = sqlServer.AddDatabase(ResourceNames.EmailTemplateDb);

var postgres = builder.AddPostgres("postgres")
    .WithEndpoint(port: 5432, targetPort: 5432, name: "tcp")
    .WithPgWeb(p => p.WithHostPort(8082))
    .WithDataVolume("inboxHero-postgres")
    .WithLifetime(ContainerLifetime.Persistent);

var analyticsDb = postgres.AddDatabase(ResourceNames.AnalyticsDb);

// Azure Storage (used by both Azure Functions and EmailTemplateService)
var storage = builder.AddAzureStorage("inboxHero-storage")
                     .RunAsEmulator();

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
    .WithHttpEndpoint(port: 5100, name: "http")
    .WithHttpsEndpoint(port: 5101, name: "https")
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
    .WithHttpEndpoint(port: 7071, name: "http");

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
    .WithHttpEndpoint(port: 5102, name: "http")
    .WithHttpsEndpoint(port: 5103, name: "https")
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
    .WithHttpEndpoint(port: 5104, name: "http")
    .WithHttpsEndpoint(port: 5105, name: "https")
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
    .WithHttpEndpoint(port: 5106, name: "http")
    .WithHttpsEndpoint(port: 5107, name: "https")
    .WithIconName("ChartMultiple", IconVariant.Filled);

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
    .WithHttpEndpoint(port: 5108, name: "http")
    .WithHttpsEndpoint(port: 5109, name: "https")
    .WithIconName("Calendar", IconVariant.Filled);

// Mailpit — local SMTP sink for development email testing
var mailpit = builder.AddContainer("mailpit", "axllent/mailpit", "latest")
    .WithHttpEndpoint(port: 8025, targetPort: 8025, name: "http")
    .WithEndpoint(port: 1025, targetPort: 1025, name: "smtp", scheme: "tcp")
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
    .WithHttpEndpoint(port: 5110, name: "http")
    .WithHttpsEndpoint(port: 5111, name: "https")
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
    .WithHttpEndpoint(port: 5000, name: "http")
    .WithHttpsEndpoint(port: 5001, name: "https");

// Angular Web Frontend
builder.AddJavaScriptApp("inboxhero-web", "../../Web/InboxHero.Web", "start")
    .WithReference(apiGateway)
    .WaitFor(apiGateway)
    .WithHttpEndpoint(port: 4200, targetPort: 4200)
    .WithExternalHttpEndpoints()
    .PublishAsDockerFile();

builder.AddAzureFunctionsProject<Projects.InboxHero_CampaignService_AzureFunctions>("inboxhero-campaignservice-azurefunctions")
    .WithReference(campaignService)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.CampaignEvents)
    .EnsureTopicExists(kafka, TopicNames.CampaignEventsDlq)
    .WithHttpEndpoint(port: 7072, name: "http");

builder.Build().Run();
