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
    .WithKafkaUI()
    .WithDataVolume("inboxHero-kafka")
    .WithLifetime(ContainerLifetime.Persistent);

var elasticsearch = builder.AddElasticsearch(ResourceNames.Elasticsearch)
    .WithDataVolume("inboxHero-elasticsearch")
     .WithEnvironment("xpack.security.enabled", "false")
     .WithLifetime(ContainerLifetime.Persistent);

// Kibana (Elasticsearch UI)
var kibana = builder.AddContainer("kibana", "docker.elastic.co/kibana/kibana", "8.14.1")
    .WithReference(elasticsearch)
    .WithEnvironment("ELASTICSEARCH_HOSTS", elasticsearch.GetEndpoint("http"))
    .WithHttpEndpoint(targetPort: 5601, name: "http")
    .WaitFor(elasticsearch)
    .WithLifetime(ContainerLifetime.Persistent)
    .WithParentRelationship(elasticsearch);

// Redis for caching
var redis = builder.AddRedis(ResourceNames.Redis)
    .WithDataVolume("inboxHero-redis")
    .WithLifetime(ContainerLifetime.Persistent)
    .WithRedisInsight();

// SQL Server for EmailTemplateService
var sqlServer = builder.AddSqlServer("sqlserver")
    .WithDataVolume("inboxHero-sqlserver")
    .WithLifetime(ContainerLifetime.Persistent);

var emailTemplateDb = sqlServer.AddDatabase(ResourceNames.EmailTemplateDb);

// Azure Storage (used by both Azure Functions and EmailTemplateService)
var storage = builder.AddAzureStorage("inboxHero-storage")
                     .RunAsEmulator();

var blobs = storage.AddBlobs(ResourceNames.TemplateStorage);

var contactServices = builder.AddProject<Projects.InboxHero_ContactManagementApi>("inboxhero-contactmanagement")
    .WithReference(contactDb)
    .WaitFor(contactDb)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.ContactEvents)
    .EnsureTopicExists(kafka, TopicNames.ContactEventsDlq)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch);

builder.AddAzureFunctionsProject<Projects.InboxHero_AzureFunctions>("inboxhero-azurefunctions")
    .WithHostStorage(storage)
    .WaitFor(storage)
    .WithReference(cosmos)
    .WaitFor(cosmos)
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch);

var segmentDb = cosmos.AddCosmosDatabase(ResourceNames.SegmentationDb, ResourceNames.CosmosDatabase.Segmentation);

var segmentationService = builder.AddProject<Projects.InboxHero_SegmentationService>("inboxhero-segmentationservice")
    .WithReference(segmentDb)
    .WaitFor(segmentDb)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.SegmentEvents)
    .EnsureTopicExists(kafka, TopicNames.SegmentEventsDlq);

var emailTemplateService = builder.AddProject<Projects.InboxHero_EmailTemplateService>("inboxhero-emailtemplateservice")
    .WithReference(emailTemplateDb)
    .WaitFor(emailTemplateDb)
    .WithReference(blobs)
    .WaitFor(blobs)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.TemplateEvents)
    .EnsureTopicExists(kafka, TopicNames.TemplateEventsDlq);

var campaignService = builder.AddProject<Projects.InboxHero_CampaignService>("inboxhero-campaignservice")
    .WithReference(sqlServer.AddDatabase(ResourceNames.CampaignDb))
    .WaitFor(sqlServer)
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(redis)
    .WaitFor(redis)
    .WithReference(segmentationService)
    .WaitFor(segmentationService)
    .WithReference(emailTemplateService)
    .WaitFor(emailTemplateService);

// API Gateway - aggregates all services with YARP and Scalar UI
var apiGateway = builder.AddProject<Projects.InboxHero_ApiGateway>("inboxhero-apigateway")
    .WithReference(contactServices)
    .WithReference(segmentationService)
    .WithReference(emailTemplateService)
    .WithReference(campaignService)
    .WaitFor(contactServices)
    .WaitFor(segmentationService)
    .WaitFor(emailTemplateService)
    .WaitFor(campaignService);

// Angular Web Frontend
builder.AddJavaScriptApp("inboxhero-web", "../../Web/InboxHero.Web", "start")
    .WithReference(apiGateway)
    .WaitFor(apiGateway)
    .WithHttpEndpoint(targetPort: 4200)
    .WithExternalHttpEndpoints()
    .PublishAsDockerFile();

builder.AddAzureFunctionsProject<Projects.InboxHero_CampaignService_AzureFunctions>("inboxhero-campaignservice-azurefunctions")
    .WithReference(campaignService)
    .WaitFor(campaignService)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.CampaignEvents)
    .EnsureTopicExists(kafka, TopicNames.CampaignEventsDlq);

builder.Build().Run();
