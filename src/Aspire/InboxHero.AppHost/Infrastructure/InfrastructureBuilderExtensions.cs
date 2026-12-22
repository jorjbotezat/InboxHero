namespace InboxHero.AppHost.Infrastructure;

public static class InfrastructureBuilderExtensions
{
    public static InfrastructureResources AddInboxHeroInfrastructure(this IDistributedApplicationBuilder builder)
    {
        var (cosmos, contactDb, segmentDb) = AddCosmosDatabases(builder);
        var (sqlServer, emailTemplateDb, campaignDb, journeyDb, tenantManagementDb) = AddSqlServerDatabases(builder);
        var (postgres, analyticsDb, templateCatalogDb, contactVectorDb, segmentationVectorDb) = AddPostgresDatabases(builder);

        var databases = new DatabaseResources(
            cosmos, contactDb, segmentDb,
            sqlServer, emailTemplateDb, campaignDb, journeyDb, tenantManagementDb,
            postgres, analyticsDb, templateCatalogDb, contactVectorDb, segmentationVectorDb);

        var storage = AddStorageResources(builder);
        var kafka = AddKafkaMessaging(builder);
        var elasticsearch = AddElasticsearchWithKibana(builder);
        var redis = AddRedisCache(builder);
        var (keycloak, keycloakAdminSecret) = AddKeycloakIdentity(builder);
        var appConfig = AddAppConfiguration(builder);
        var mailpit = AddMailpit(builder);
        var geminiApiKey = builder.AddParameter("gemini-api-key", secret: true);
        var geminiModel = builder.Configuration["Gemini:Model"] ?? InboxHero.AppHost.Extensions.ResourceBuilderExtensions.DefaultGeminiModel;

        return new InfrastructureResources(
            databases,
            storage,
            new MessagingResources(kafka),
            keycloak,
            keycloakAdminSecret,
            elasticsearch,
            redis,
            appConfig,
            mailpit,
            geminiApiKey,
            geminiModel);
    }

    private static (
        IResourceBuilder<AzureCosmosDBResource> Cosmos,
        IResourceBuilder<AzureCosmosDBDatabaseResource> ContactDb,
        IResourceBuilder<AzureCosmosDBDatabaseResource> SegmentDb) AddCosmosDatabases(IDistributedApplicationBuilder builder)
    {
        var cosmos = builder.AddAzureCosmosDB(ResourceNames.Cosmos)
            .RunAsEmulator(options =>
            {
                options.WithDataExplorer();
                options.WithDataVolume("inboxHero-cosmosDb");
                options.WithGatewayPort(8081);
                options.WithLifetime(ContainerLifetime.Persistent);
            });

        var contactDb = cosmos.AddCosmosDatabase(ResourceNames.ContactManagementDb, ResourceNames.CosmosDatabase.Contacts);
        var segmentDb = cosmos.AddCosmosDatabase(ResourceNames.SegmentationDb, ResourceNames.CosmosDatabase.Segmentation);
        return (cosmos, contactDb, segmentDb);
    }

    private static (
        IResourceBuilder<SqlServerServerResource> SqlServer,
        IResourceBuilder<SqlServerDatabaseResource> EmailTemplateDb,
        IResourceBuilder<SqlServerDatabaseResource> CampaignDb,
        IResourceBuilder<SqlServerDatabaseResource> JourneyDb,
        IResourceBuilder<SqlServerDatabaseResource> TenantManagementDb) AddSqlServerDatabases(IDistributedApplicationBuilder builder)
    {
        var sqlServer = builder.AddSqlServer(ResourceNames.SqlServer)
            .WithEndpoint("tcp", e => e.Port = 1433)
            .WithDataVolume("inboxHero-sqlserver")
            .WithLifetime(ContainerLifetime.Persistent);

        var emailTemplateDb = sqlServer.AddDatabase(ResourceNames.EmailTemplateDb);
        var campaignDb = sqlServer.AddDatabase(ResourceNames.CampaignDb);
        var journeyDb = sqlServer.AddDatabase(ResourceNames.JourneyDb);
        var tenantManagementDb = sqlServer.AddDatabase(ResourceNames.TenantManagementDb);
        return (sqlServer, emailTemplateDb, campaignDb, journeyDb, tenantManagementDb);
    }

    private static (
        IResourceBuilder<PostgresServerResource> Postgres,
        IResourceBuilder<PostgresDatabaseResource> AnalyticsDb,
        IResourceBuilder<PostgresDatabaseResource> TemplateCatalogDb,
        IResourceBuilder<PostgresDatabaseResource> ContactVectorDb,
        IResourceBuilder<PostgresDatabaseResource> SegmentationVectorDb) AddPostgresDatabases(IDistributedApplicationBuilder builder)
    {
        var postgres = builder.AddPostgres(ResourceNames.Postgres)
            .WithImage("pgvector/pgvector", "pg17")
            .WithEndpoint("tcp", e => e.Port = 5432)
            .WithPgWeb(p => p.WithHostPort(8082))
            .WithDataVolume("inboxHero-postgres")
            .WithLifetime(ContainerLifetime.Persistent);

        var analyticsDb = postgres.AddDatabase(ResourceNames.AnalyticsDb);
        var templateCatalogDb = postgres.AddDatabase(ResourceNames.TemplateCatalogDb);
        var contactVectorDb = postgres.AddDatabase(ResourceNames.ContactImportVectorDb);
        var segmentationVectorDb = postgres.AddDatabase(ResourceNames.SegmentationVectorDb);
        return (postgres, analyticsDb, templateCatalogDb, contactVectorDb, segmentationVectorDb);
    }

    private static StorageResources AddStorageResources(IDistributedApplicationBuilder builder)
    {
        var storage = builder.AddAzureStorage(ResourceNames.Storage)
            .RunAsEmulator(e => e
                .WithDataVolume("inboxHero-azurite")
                .WithLifetime(ContainerLifetime.Persistent));

        var templateBlobs = storage.AddBlobs(ResourceNames.TemplateStorage).WithIconName("Storage", IconVariant.Filled);
        var catalogBlobs = storage.AddBlobs(ResourceNames.TemplateCatalogStorage).WithIconName("Storage", IconVariant.Filled);
        var exportBlobs = storage.AddBlobs(ResourceNames.ExportStorage).WithIconName("Storage", IconVariant.Filled);
        var importTables = storage.AddTables(ResourceNames.ContactImportTables).WithIconName("Table", IconVariant.Filled);

        return new StorageResources(storage, templateBlobs, catalogBlobs, exportBlobs, importTables);
    }

    private static IResourceBuilder<KafkaServerResource> AddKafkaMessaging(IDistributedApplicationBuilder builder)
    {
        builder.Eventing.Subscribe<AfterResourcesCreatedEvent>(KafkaTopicLifecycleHook.HandleAsync);

        return builder.AddKafka(ResourceNames.Kafka)
            .WithKafkaUI(k => k.WithHostPort(8080))
            .WithEndpoint("tcp", e => e.Port = 9092)
            .WithDataVolume("inboxHero-kafka")
            .WithLifetime(ContainerLifetime.Persistent);
    }

    private static IResourceBuilder<ElasticsearchResource> AddElasticsearchWithKibana(IDistributedApplicationBuilder builder)
    {
        var elasticsearch = builder.AddElasticsearch(ResourceNames.Elasticsearch)
            .WithEndpoint("http", e => e.Port = 9200)
            .WithDataVolume("inboxHero-elasticsearch")
            .WithEnvironment("xpack.security.enabled", "false")
            .WithLifetime(ContainerLifetime.Persistent);

        builder.AddContainer(ResourceNames.Kibana, "docker.elastic.co/kibana/kibana", "8.14.1")
            .WithReference(elasticsearch)
            .WithEnvironment("ELASTICSEARCH_HOSTS", elasticsearch.GetEndpoint("http"))
            .WithHttpEndpoint(port: 5601, targetPort: 5601, name: "http")
            .WaitFor(elasticsearch)
            .WithLifetime(ContainerLifetime.Persistent)
            .WithParentRelationship(elasticsearch);

        return elasticsearch;
    }

    private static IResourceBuilder<RedisResource> AddRedisCache(IDistributedApplicationBuilder builder) =>
        builder.AddRedis(ResourceNames.Redis)
            .WithEndpoint("tcp", e => e.Port = 6379)
            .WithDataVolume("inboxHero-redis")
            .WithLifetime(ContainerLifetime.Persistent)
            .WithPersistence(TimeSpan.FromSeconds(10))
            .WithRedisInsight(r => r.WithHostPort(5540));

    private static (IResourceBuilder<KeycloakResource> Keycloak, IResourceBuilder<ParameterResource> AdminClientSecret) AddKeycloakIdentity(
        IDistributedApplicationBuilder builder)
    {
        var keycloak = builder.AddKeycloak(ResourceNames.Keycloak, port: 18080)
            .WithLifetime(ContainerLifetime.Persistent)
            .WithRealmImport("../../../keycloak")
            .WithBindMount("../../../keycloak/themes", "/opt/keycloak/themes");

        var adminClientSecret = builder.AddParameter("keycloak-admin-client-secret", secret: true);
        return (keycloak, adminClientSecret);
    }

    private static IResourceBuilder<AzureAppConfigurationResource> AddAppConfiguration(IDistributedApplicationBuilder builder) =>
        builder.AddAzureAppConfiguration(ResourceNames.AppConfiguration)
            .RunAsEmulator(emulator =>
            {
                emulator.WithDataVolume("inboxHero-appconfig");
                emulator.WithLifetime(ContainerLifetime.Persistent);
            });

    private static IResourceBuilder<ContainerResource> AddMailpit(IDistributedApplicationBuilder builder) =>
        builder.AddContainer(ResourceNames.Mailpit, "axllent/mailpit", "latest")
            .WithHttpEndpoint(port: 8025, targetPort: 8025, name: "http")
            .WithEndpoint(port: 1025, targetPort: 1025, name: "smtp", scheme: "tcp", isProxied: false)
            .WithLifetime(ContainerLifetime.Persistent);
}
