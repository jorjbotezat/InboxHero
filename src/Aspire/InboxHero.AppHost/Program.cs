var builder = DistributedApplication.CreateBuilder(args);

var infra = builder.AddInboxHeroInfrastructure();
var services = builder.AddBackendServices();

services.ContactManagement
    .WithReferenceAndWait(infra.Databases.ContactDb)
    .WithReferenceAndWait(infra.Storage.ImportTables)
    .WithExportStorage(infra.Storage.ExportBlobs)
    .WithReferenceAndWait(infra.Databases.ContactVectorDb)
    .WithKafka(infra.Messaging.Kafka,
        TopicNames.ContactEvents, TopicNames.ContactEventsDlq,
        TopicNames.ContactImportEvents, TopicNames.ContactImportEventsDlq)
    .WithReferenceAndWait(infra.Elasticsearch)
    .WithReferenceAndWait(infra.Redis)
    .WithKeycloakAuth(infra.Keycloak)
    .WithGeminiAi(infra.GeminiApiKey, infra.GeminiModel);

services.Segmentation
    .WithReferenceAndWait(infra.Databases.SegmentDb)
    .WithReferenceAndWait(infra.Databases.SegmentationVectorDb)
    .WithExportStorage(infra.Storage.ExportBlobs)
    .WithReferenceAndWait(infra.Elasticsearch)
    .WithKafka(infra.Messaging.Kafka, TopicNames.SegmentEvents, TopicNames.SegmentEventsDlq)
    .WithReferenceAndWait(infra.Redis)
    .WithReference(services.ContactManagement)
    .WithReference(services.Analytics)
    .WithKeycloakAuth(infra.Keycloak)
    .WithGeminiAi(infra.GeminiApiKey, infra.GeminiModel);

services.EmailTemplate
    .WithReferenceAndWait(infra.Databases.EmailTemplateDb)
    .WithReferenceAndWait(infra.Storage.TemplateBlobs)
    .WithKafka(infra.Messaging.Kafka, TopicNames.TemplateEvents, TopicNames.TemplateEventsDlq)
    .WithKeycloakAuth(infra.Keycloak);

services.Analytics
    .WithReferenceAndWait(infra.Databases.AnalyticsDb)
    .WithExportStorage(infra.Storage.ExportBlobs)
    .WithKafka(infra.Messaging.Kafka,
        TopicNames.AnalyticsEvents, TopicNames.AnalyticsEventsDlq, TopicNames.EmailEvents)
    .WithReferenceAndWait(infra.Redis)
    .WithKeycloakAuth(infra.Keycloak)
    .WithGeminiAi(infra.GeminiApiKey, infra.GeminiModel);

services.EngagementProjection
    .WithKafka(infra.Messaging.Kafka,
        TopicNames.AnalyticsEvents, TopicNames.AnalyticsEventsDlq,
        TopicNames.EmailEvents, TopicNames.EmailEventsDlq)
    .WithReferenceAndWait(infra.Elasticsearch)
    .WithServiceAndWait(services.Analytics);

services.Campaign
    .WithReference(infra.Databases.CampaignDb)
    .WaitFor(infra.Databases.SqlServer)
    .WithKafka(infra.Messaging.Kafka,
        TopicNames.CampaignEvents, TopicNames.CampaignEventsDlq, TopicNames.EmailEvents)
    .WithReferenceAndWait(infra.Redis)
    .WithKeycloakAuth(infra.Keycloak)
    .WithReference(services.Segmentation)
    .WithReference(services.EmailTemplate);

services.Journey
    .WithReference(infra.Databases.JourneyDb)
    .WaitFor(infra.Databases.SqlServer)
    .WithKafka(infra.Messaging.Kafka,
        TopicNames.JourneyEvents, TopicNames.JourneyEventsDlq,
        TopicNames.ContactEvents, TopicNames.CampaignEvents,
        TopicNames.EmailEvents, TopicNames.AnalyticsEvents)
    .WithReferenceAndWait(infra.Redis)
    .WithKeycloakAuth(infra.Keycloak)
    .WithReference(services.Campaign)
    .WithReference(services.Segmentation)
    .WithReference(services.Analytics)
    .WithReference(services.ContactManagement);

services.EmailSending
    .WithKafka(infra.Messaging.Kafka,
        TopicNames.EmailEvents, TopicNames.EmailEventsDlq, TopicNames.EmailDeadLetter,
        TopicNames.JourneyEvents)
    .WithReferenceAndWait(infra.Redis)
    .WithReferenceAndWait(infra.AppConfiguration)
    .WithSmtp(infra.Mailpit)
    .WithReference(services.Analytics)
    .WithReference(services.Campaign)
    .WithEnvironment("TrackingBaseUrl", services.Analytics.GetEndpoint("http").PrimaryBrowserOrigin);

services.TenantManagement
    .WithReferenceAndWait(infra.Databases.TenantManagementDb)
    .WithKeycloakAuth(infra.Keycloak)
    .WithKeycloakAdminApi(infra.Keycloak)
    .WithEnvironment("KeycloakAdmin__Credentials__Secret", infra.KeycloakAdminClientSecret);

services.TemplateCatalog
    .WithReferenceAndWait(infra.Databases.TemplateCatalogDb)
    .WithReferenceAndWait(infra.Storage.TemplateCatalogBlobs)
    .WithKeycloakAuth(infra.Keycloak)
    .AddTemplateCatalogSeedCommand();

services.AzureFunctions.ConfigureFunctions(infra, services);
services.ApiGateway.ConfigureGateway(infra, services);

if (builder.Environment.IsDevelopment())
{
    builder.AddSeedCommands(services);
}

var frontend = builder.AddFrontendAndDocs(services.ApiGateway);
services.ApiGateway.WithFrontendCors(frontend.Web);
services.TenantManagement.WithFrontendBaseUrl(frontend.Web);
builder.AddGatewayDevTunnel(services.ApiGateway);

await builder.Build().RunAsync();
