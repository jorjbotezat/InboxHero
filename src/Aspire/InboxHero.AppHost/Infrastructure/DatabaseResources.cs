namespace InboxHero.AppHost.Infrastructure;

public sealed record DatabaseResources(
    IResourceBuilder<AzureCosmosDBResource> Cosmos,
    IResourceBuilder<AzureCosmosDBDatabaseResource> ContactDb,
    IResourceBuilder<AzureCosmosDBDatabaseResource> SegmentDb,
    IResourceBuilder<SqlServerServerResource> SqlServer,
    IResourceBuilder<SqlServerDatabaseResource> EmailTemplateDb,
    IResourceBuilder<SqlServerDatabaseResource> CampaignDb,
    IResourceBuilder<SqlServerDatabaseResource> JourneyDb,
    IResourceBuilder<SqlServerDatabaseResource> TenantManagementDb,
    IResourceBuilder<PostgresServerResource> Postgres,
    IResourceBuilder<PostgresDatabaseResource> AnalyticsDb,
    IResourceBuilder<PostgresDatabaseResource> TemplateCatalogDb,
    IResourceBuilder<PostgresDatabaseResource> ContactVectorDb,
    IResourceBuilder<PostgresDatabaseResource> SegmentationVectorDb);
