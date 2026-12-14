#pragma warning disable ASPIRERESOURCETRAITS001

var builder = DistributedApplication.CreateBuilder(args);

var contactServices = builder.AddDotnetProject(ResourceNames.Services.ContactManagementService, "../../Services/InboxHero.ContactManagementApi/InboxHero.ContactManagementApi.csproj")
    .WithDisplayOrder(80);
var segmentationService = builder.AddDotnetProject(ResourceNames.Services.SegmentationService, "../../Services/InboxHero.SegmentationService/InboxHero.SegmentationService.csproj")
    .WithDisplayOrder(75);
var campaignService = builder.AddDotnetProject(ResourceNames.Services.CampaignService, "../../Services/InboxHero.CampaignService/InboxHero.CampaignService.csproj")
    .WithDisplayOrder(70);
var emailTemplateService = builder.AddDotnetProject(ResourceNames.Services.EmailTemplateService, "../../Services/InboxHero.EmailTemplateService/InboxHero.EmailTemplateService.csproj")
    .WithDisplayOrder(65);
var emailSendingService = builder.AddDotnetProject(ResourceNames.Services.EmailSendingService, "../../Services/InboxHero.EmailSendingService/InboxHero.EmailSendingService.csproj")
    .WithDisplayOrder(55);
var analyticsService = builder.AddDotnetProject(ResourceNames.Services.AnalyticsService, "../../Services/InboxHero.AnalyticsService/InboxHero.AnalyticsService.csproj")
    .WithDisplayOrder(50);
var engagementProjectionService = builder.AddDotnetProject(ResourceNames.Services.EngagementProjectionService, "../../Services/InboxHero.EngagementProjectionService/InboxHero.EngagementProjectionService.csproj")
    .WithDisplayOrder(45);
var tenantManagementService = builder.AddDotnetProject(ResourceNames.Services.TenantManagementService, "../../Services/InboxHero.TenantManagementService/InboxHero.TenantManagementService.csproj")
    .WithDisplayOrder(40);
var templateCatalogService = builder.AddDotnetProject(ResourceNames.Services.TemplateCatalogService, "../../Services/InboxHero.TemplateCatalogService/InboxHero.TemplateCatalogService.csproj")
    .WithDisplayOrder(60);
var azureFunctions = builder.AddAzureFunctionsProject<Projects.InboxHero_AzureFunctions>("inboxhero-azurefunctions")
    .WithDisplayOrder(35);
var campaingAzureFunctions = builder.AddAzureFunctionsProject<Projects.InboxHero_CampaignService_AzureFunctions>("inboxhero-campaignservice-azurefunctions")
    .WithDisplayOrder(30);
var apiGateway = builder.AddDotnetProject("inboxhero-apigateway", "../../Services/InboxHero.ApiGateway/InboxHero.ApiGateway.csproj")
    .WithDisplayOrder(90);
var ui = builder.AddJavaScriptApp("inboxhero-web", "../../Web/InboxHero.Web", "start:aspire")
    .WithDisplayOrder(100);

var cosmos = builder.AddAzureCosmosDB(ResourceNames.Cosmos)
    .RunAsEmulator(options =>
    {
        options.WithDataExplorer();
        options.WithDataVolume("inboxHero-cosmosDb");
        options.WithGatewayPort(8081);
        options.WithLifetime(ContainerLifetime.Persistent);
    });

var contactDb = cosmos.AddCosmosDatabase(ResourceNames.ContactManagementDb, ResourceNames.CosmosDatabase.Contacts);

// Keycloak — Identity Provider for authentication and authorization
var keycloak = builder.AddKeycloak(ResourceNames.Keycloak, port: 18080)
    .WithLifetime(ContainerLifetime.Persistent)
    .WithRealmImport("../../../keycloak")
    .WithBindMount("../../../keycloak/themes", "/opt/keycloak/themes");
var keycloakAdminClientSecret = builder.AddParameter("keycloak-admin-client-secret", secret: true);

// Register eventing subscriber to create Kafka topics
builder.Eventing.Subscribe<AfterResourcesCreatedEvent>(KafkaTopicLifecycleHook.HandleAsync);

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
builder.AddContainer("kibana", "docker.elastic.co/kibana/kibana", "8.14.1")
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
var tenantManagementDb = sqlServer.AddDatabase(ResourceNames.TenantManagementDb);

var postgres = builder.AddPostgres("postgres")
    .WithImage("pgvector/pgvector", "pg17")
    .WithEndpoint("tcp", e => e.Port = 5432)
    .WithPgWeb(p => p.WithHostPort(8082))
    .WithDataVolume("inboxHero-postgres")
    .WithLifetime(ContainerLifetime.Persistent);

var analyticsDb = postgres.AddDatabase(ResourceNames.AnalyticsDb);
var templateCatalogDb = postgres.AddDatabase(ResourceNames.TemplateCatalogDb);
var contactVectorDb = postgres.AddDatabase(ResourceNames.ContactImportVectorDb);
var segmentationVectorDb = postgres.AddDatabase(ResourceNames.SegmentationVectorDb);

// Azure Storage (used by both Azure Functions, EmailTemplateService, and ContactManagementApi)
var storage = builder.AddAzureStorage("inboxHero-storage")
                     .RunAsEmulator(e => e
                         .WithDataVolume("inboxHero-azurite")
                         .WithLifetime(ContainerLifetime.Persistent));

var blobs = storage.AddBlobs(ResourceNames.TemplateStorage)
        .WithIconName("Storage", IconVariant.Filled);

var exportBlobs = storage.AddBlobs(ResourceNames.ExportStorage)
        .WithIconName("Storage", IconVariant.Filled);

var importTables = storage.AddTables(ResourceNames.ContactImportTables)
        .WithIconName("Table", IconVariant.Filled);

var appConfig = builder.AddAzureAppConfiguration(ResourceNames.AppConfiguration)
    .RunAsEmulator(emulator =>
    {
        emulator.WithDataVolume("inboxHero-appconfig");
        emulator.WithLifetime(ContainerLifetime.Persistent);
    });

var geminiApiKey = builder.AddParameter("gemini-api-key", secret: true);

contactServices
    .WithReference(contactDb)
    .WaitFor(contactDb)
    .WithReference(importTables)
    .WaitFor(importTables)
    .WithReference(exportBlobs)
    .WaitFor(exportBlobs)
    .WithReference(contactVectorDb)
    .WaitFor(contactVectorDb)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.ContactEvents)
    .EnsureTopicExists(kafka, TopicNames.ContactEventsDlq)
    .EnsureTopicExists(kafka, TopicNames.ContactImportEvents)
    .EnsureTopicExists(kafka, TopicNames.ContactImportEventsDlq)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch)
    .WithKeycloakAuth(keycloak)
    .WithEnvironment("Gemini__ApiKey", geminiApiKey)
    .WithEnvironment("Gemini__Model", builder.Configuration["Gemini:Model"] ?? "gemini-3.8-flash")
    .WithEndpoint("http", e => e.Port = 5100)
    .WithEndpoint("https", e => e.Port = 5101)
    .WithIconName("BookContacts", IconVariant.Filled);

var segmentDb = cosmos.AddCosmosDatabase(ResourceNames.SegmentationDb, ResourceNames.CosmosDatabase.Segmentation);

segmentationService
    .WithReference(segmentDb)
    .WaitFor(segmentDb)
    .WithReference(segmentationVectorDb)
    .WaitFor(segmentationVectorDb)
    .WithReference(exportBlobs)
    .WaitFor(exportBlobs)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch)
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(contactServices)
    .WithReference(analyticsService)
    .EnsureTopicExists(kafka, TopicNames.SegmentEvents)
    .EnsureTopicExists(kafka, TopicNames.SegmentEventsDlq)
    .WithKeycloakAuth(keycloak)
    .WithEnvironment("Gemini__ApiKey", geminiApiKey)
    .WithEnvironment("Gemini__Model", builder.Configuration["Gemini:Model"] ?? "gemini-3.8-flash")
    .WithEndpoint("http", e => e.Port = 5102)
    .WithEndpoint("https", e => e.Port = 5103)
    .WithIconName("Filter", IconVariant.Filled);

emailTemplateService
    .WithReference(emailTemplateDb)
    .WaitFor(emailTemplateDb)
    .WithReference(blobs)
    .WaitFor(blobs)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.TemplateEvents)
    .EnsureTopicExists(kafka, TopicNames.TemplateEventsDlq)
    .WithKeycloakAuth(keycloak)
    .WithEndpoint("http", e => e.Port = 5104)
    .WithEndpoint("https", e => e.Port = 5105)
    .WithIconName("ContentView", IconVariant.Filled);

analyticsService
    .WithReference(analyticsDb)
    .WaitFor(analyticsDb)
    .WithReference(exportBlobs)
    .WaitFor(exportBlobs)
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(redis)
    .WaitFor(redis)
    .EnsureTopicExists(kafka, TopicNames.AnalyticsEvents)
    .EnsureTopicExists(kafka, TopicNames.AnalyticsEventsDlq)
    .EnsureTopicExists(kafka, TopicNames.EmailEvents)
    .WithKeycloakAuth(keycloak)
    .WithEnvironment("Gemini__ApiKey", geminiApiKey)
    .WithEnvironment("Gemini__Model", builder.Configuration["Gemini:Model"] ?? "gemini-3.8-flash")
    .WithEndpoint("http", e => e.Port = 5106)
    .WithEndpoint("https", e => e.Port = 5107)
    .WithIconName("ChartMultiple", IconVariant.Filled);

azureFunctions
    .WithHostStorage(storage)
    .WaitFor(storage)
    .WithReference(cosmos)
    .WaitFor(cosmos)
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch)
    .WithReference(analyticsService)
    .WaitFor(analyticsService)
    .WithReference(contactServices)
    .WaitFor(contactServices)
    .WithEndpoint("http", e => { e.Port = 7071; e.TargetPort = 7071; });

engagementProjectionService
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch)
    .WithReference(analyticsService)
    .WaitFor(analyticsService)
    .EnsureTopicExists(kafka, TopicNames.AnalyticsEvents)
    .EnsureTopicExists(kafka, TopicNames.AnalyticsEventsDlq)
    .EnsureTopicExists(kafka, TopicNames.EmailEvents)
    .EnsureTopicExists(kafka, TopicNames.EmailEventsDlq)
    .WithEndpoint("http", e => e.Port = 5112)
    .WithEndpoint("https", e => e.Port = 5113)
    .WithIconName("ProjectionScreen", IconVariant.Filled);

campaignService
    .WithReference(sqlServer.AddDatabase(ResourceNames.CampaignDb))
    .WaitFor(sqlServer)
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(redis)
    .WaitFor(redis)
    .WithKeycloakAuth(keycloak)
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

emailSendingService
    .WithReference(kafka)
    .WaitFor(kafka)
    .WithReference(redis)
    .WaitFor(redis)
    .WithReference(appConfig)
    .WaitFor(appConfig)
    .WithReference(mailpit.GetEndpoint("smtp"))
    .WaitFor(mailpit)
    .WithEnvironment("Smtp__Host", mailpit.GetEndpoint("smtp").Property(EndpointProperty.Host))
    .WithEnvironment("Smtp__Port", mailpit.GetEndpoint("smtp").Property(EndpointProperty.Port))
    .WithReference(analyticsService)
    .WithEnvironment("TrackingBaseUrl", analyticsService.GetEndpoint("http").PrimaryBrowserOrigin)
    .EnsureTopicExists(kafka, TopicNames.EmailEvents)
    .EnsureTopicExists(kafka, TopicNames.EmailEventsDlq)
    .EnsureTopicExists(kafka, TopicNames.EmailDeadLetter)
    .WithEndpoint("http", e => e.Port = 5110)
    .WithEndpoint("https", e => e.Port = 5111)
    .WithIconName("Mail", IconVariant.Filled);

// TenantManagementService — platform user provisioning, invitation lifecycle, tenant membership
tenantManagementService
    .WithReference(tenantManagementDb)
    .WaitFor(tenantManagementDb)
    .WithKeycloakAuth(keycloak)
    .WithKeycloakAdminApi(keycloak)
    .WithEnvironment("KeycloakAdmin__Credentials__Secret", keycloakAdminClientSecret)
    .WithEndpoint("http", e => e.Port = 5114)
    .WithEndpoint("https", e => e.Port = 5115)
    .WithIconName("PeopleTeam", IconVariant.Filled);

if (builder.Environment.IsDevelopment())
{
    builder.AddSeedGrpcClients(tenantManagementService, contactServices, segmentationService);
    tenantManagementService.AddTenantManagementSeedCommands();
    contactServices.AddContactSeedCommands();
    segmentationService.AddSegmentationSeedCommands();
}

// TemplateCatalogService — global platform email template catalog
templateCatalogService
    .WithReference(templateCatalogDb)
    .WaitFor(templateCatalogDb)
    .WithReference(blobs)
    .WaitFor(blobs)
    .WithKeycloakAuth(keycloak)
    .WithEndpoint("http", e => e.Port = 5116)
    .WithEndpoint("https", e => e.Port = 5117)
    .WithIconName("BookContacts", IconVariant.Filled)
    .WithHttpCommand(
        path: "/api/catalog/seed",
        displayName: "Populate Template Catalog",
        commandOptions: new HttpCommandOptions
        {
            Description = "Seeds curated Unlayer email templates (HTML + JSON) from the repository into Azure Blob Storage and PostgreSQL.",
            Method = HttpMethod.Post,
            IconName = "DatabaseArrowUp",
            IconVariant = IconVariant.Filled,
            IsHighlighted = true,
            ConfirmationMessage = "Populate the Email Template Catalog with starter Unlayer templates from the repository?"
        });

// API Gateway - aggregates all services with YARP and Scalar UI
apiGateway
    .WithReference(exportBlobs)
    .WithReference(contactServices)
    .WithReference(segmentationService)
    .WithReference(emailTemplateService)
    .WithReference(campaignService)
    .WithReference(analyticsService)
    .WithReference(tenantManagementService)
    .WithReference(templateCatalogService)
    .WithKeycloakAuth(keycloak)
    .WaitFor(exportBlobs)
    .WaitFor(contactServices)
    .WaitFor(segmentationService)
    .WaitFor(emailTemplateService)
    .WaitFor(campaignService)
    .WaitFor(analyticsService)
    .WaitFor(tenantManagementService)
    .WaitFor(templateCatalogService)
    .WithEndpoint("http", e => e.Port = 5000)
    .WithEndpoint("https", e => e.Port = 5001);

builder.AddDevTunnel("inboxhero-gateway")
    .WithReference(apiGateway.GetEndpoint("https"))
    .WithAnonymousAccess();

// Angular Web Frontend
ui
    .WithReference(apiGateway)
    .WaitFor(apiGateway)
    .WithHttpEndpoint(port: 4200, targetPort: 4201)
    .WithExternalHttpEndpoints()
    .PublishAsDockerFile();

// Interactive Architecture & Event Catalog (explicit on-demand local preview)
builder.AddJavaScriptApp("eventcatalog", "../../../docs/eventcatalog", "dev")
    .WithHttpEndpoint(port: 3000, env: "PORT")
    .WithUrlForEndpoint("http", url =>
    {
        url.DisplayText = "EventCatalog";
        url.Url = "/InboxHero";
    })
    .WithExternalHttpEndpoints()
    .WithExplicitStart()
    .WithIconName("BookOpen", IconVariant.Filled);

var uiHttpEndpoint = ui.GetEndpoint("http");
apiGateway.WithEnvironment("Cors__AllowedOrigins", uiHttpEndpoint.BrowserOrigins);
tenantManagementService.WithEnvironment("TenantManagement__FrontendBaseUrl", uiHttpEndpoint.PrimaryBrowserOrigin);

campaingAzureFunctions
    .WithHostStorage(storage)
    .WithReference(campaignService)
    .WaitFor(campaignService)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, TopicNames.CampaignEvents)
    .EnsureTopicExists(kafka, TopicNames.CampaignEventsDlq)
    .WithEndpoint("http", e => { e.Port = 7072; e.TargetPort = 7072; });

await builder.Build().RunAsync();
