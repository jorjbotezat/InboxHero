namespace InboxHero.Shared.Aspire;

/// <summary>
/// Aspire resource / connection string names shared between the AppHost and services.
/// </summary>
public static class ResourceNames
{
    public const string Kafka = "kafka";
    public const string Cosmos = "cosmos";
    public const string Elasticsearch = "elasticsearch";
    public const string Kibana = "kibana";
    public const string Redis = "redis";
    public const string Keycloak = "keycloak";
    public const string AppConfiguration = "appconfig";
    public const string Mailpit = "mailpit";
    public const string SqlServer = "sqlserver";
    public const string Postgres = "postgres";
    public const string Storage = "inboxHero-storage";
    public const string GatewayTunnel = "inboxhero-gateway";
    public const string Web = "inboxhero-web";
    public const string EventCatalog = "eventcatalog";

    public const string ContactManagementDb = "inboxHero-ContactManagementdb";
    public const string SegmentationDb = "inboxHero-SegmentationServicedb";
    public const string EmailTemplateDb = "inboxHero-EmailTemplatesdb";
    public const string CampaignDb = "inboxHero-CampaignDb";
    public const string JourneyDb = "inboxHero-JourneyDb";
    public const string AnalyticsDb = "inboxHero-AnalyticsDb";
    public const string TenantManagementDb = "inboxhero-TenantManagementDb";
    public const string TemplateCatalogDb = "inboxHero-TemplateCatalogDb";
    public const string TemplateStorage = "inboxHero-template-storage";
    public const string TemplateCatalogStorage = "inboxHero-template-catalog-storage";
    public const string ExportStorage = "inboxHero-export-storage";
    public const string ContactImportTables = "inboxHero-contact-import-tables";
    public const string ContactImportVectorDb = "inboxHero-ContactImportVectorDb";
    public const string SegmentationVectorDb = "inboxHero-SegmentationVectorDb";

    public static class AzureTableNames
    {
        public const string CsvImportJobs = "CsvImportJobs";
        public const string CsvImportStaging = "CsvImportStaging";
    }

    /// <summary>
    /// Cosmos DB logical database names (the second arg to <c>AddCosmosDatabase</c>
    /// and the <c>databaseName</c> in EF Core <c>UseCosmos</c>).
    /// </summary>
    public static class CosmosDatabase
    {
        public const string Contacts = "InboxHero.ContactsApi";
        public const string Segmentation = "InboxHero.Segmentation";
    }

    /// <summary>
    /// Cosmos DB container names used in EF Core <c>HasDefaultContainer</c>
    /// and Azure Function bindings.
    /// </summary>
    public static class CosmosContainer
    {
        public const string Contacts = "Contacts";
        public const string Segments = "Segments";
    }

    /// <summary>
    /// Aspire project resource names used in <c>AddProject</c> and gRPC service URLs.
    /// The URL is <c>https://{ServiceName}</c> when using Aspire service discovery.
    /// </summary>
    public static class Services
    {
        public const string SegmentationService = "inboxhero-segmentationservice";
        public const string EmailTemplateService = "inboxhero-emailtemplateservice";
        public const string CampaignService = "inboxhero-campaignservice";
        public const string JourneyService = "inboxhero-journeyservice";
        public const string AnalyticsService = "inboxhero-analyticsservice";
        public const string ContactManagementService = "inboxhero-contactmanagement";
        public const string EmailSendingService = "inboxhero-emailsendingservice";
        public const string EngagementProjectionService = "inboxhero-engagementprojectionservice";
        public const string TenantManagementService = "inboxhero-tenantmanagementservice";
        public const string TemplateCatalogService = "inboxhero-templatecatalogservice";
        public const string ApiGateway = "inboxhero-apigateway";
        public const string AzureFunctions = "inboxhero-azurefunctions";
    }

    /// <summary>
    /// Elasticsearch index names shared across services and Azure Functions.
    /// </summary>
    public static class ElasticsearchIndex
    {
        public const string Contacts = "contacts";
        public const string ContactsTemplateName = "contacts-template";
        public const string ContactsIndexPattern = "contacts-*";
        public const string ContactCampaignInteractions = "contact-campaign-interactions";
        public const string ContactLinkClicks = "contact-link-clicks";
        public const string CampaignEngagements = "campaign-engagements";

        public static string GetTenantContactsIndex(Guid tenantId) =>
            tenantId != Guid.Empty
                ? $"{Contacts}-{tenantId:N}"
                : throw new ArgumentException("TenantId cannot be empty when resolving tenant contacts index.", nameof(tenantId));
    }
}
