using Akka.Hosting;
using InboxHero.ContactManagementApi.Infrastructure.Import;
using InboxHero.ContactManagementApi.Infrastructure.Import.Actors;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.AI;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Add(InboxHero.ContactManagementApi.Serialization.ContactManagementJsonContext.Default);
    options.SerializerOptions.TypeInfoResolverChain.Add(SharedContractsJsonContext.Default);
});

builder.Services.AddSingleton<PublishDomainEventInterceptor>();
builder.Services.AddSingleton<InboxHero.ContactManagementApi.Infrastructure.ContactSeedMetrics>();

builder.Services.AddDbContextPool<ContactManagementDbContext>((sp, options) =>
{
    options.UseCosmos(builder.Configuration.GetConnectionString(ResourceNames.ContactManagementDb)!, ResourceNames.CosmosDatabase.Contacts, (op) =>
    {
        op.ConnectionMode(ConnectionMode.Gateway);
        op.LimitToEndpoint(true);
    });
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

// PostgreSQL pgvector store for self-learning CSV column mappings
var vectorDbConnectionString = builder.Configuration.GetConnectionString(ResourceNames.ContactImportVectorDb);
var effectiveVectorConnectionString = !string.IsNullOrWhiteSpace(vectorDbConnectionString)
    ? vectorDbConnectionString
    : "Host=localhost;Database=contactvectors";
var vectorDataSourceBuilder = new NpgsqlDataSourceBuilder(effectiveVectorConnectionString);
vectorDataSourceBuilder.UseVector();
var vectorDataSource = vectorDataSourceBuilder.Build();
builder.Services.AddSingleton(vectorDataSource);

builder.Services.AddDbContextPool<CsvColumnVectorDbContext>(options =>
{
    options.UseNpgsql(vectorDataSource, npgsqlOptions => npgsqlOptions.UseVector());
});

// Azure Table Storage for CSV import staging & job state
if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(ResourceNames.ContactImportTables)))
{
    builder.AddAzureTableServiceClient(ResourceNames.ContactImportTables);
}
else
{
    builder.Services.AddSingleton(_ => new Azure.Data.Tables.TableServiceClient("UseDevelopmentStorage=true"));
}

// Google Gemini AI (IChatClient + IEmbeddingGenerator) & CSV import pipeline services
builder.Services.Configure<GeminiOptions>(builder.Configuration.GetSection(GeminiOptions.SectionName));
builder.Services.AddHttpClient<GeminiAiService>();
builder.Services.AddSingleton<IChatClient>(sp => sp.GetRequiredService<GeminiAiService>());
builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp => sp.GetRequiredService<GeminiAiService>());
builder.Services.AddScoped<ICsvColumnAiMapper, CsvColumnAiMapper>();
builder.Services.AddScoped<ICsvImportRowProcessor, CsvImportRowProcessor>();
builder.Services.AddScoped<ICsvImportJobDispatcher, CsvImportJobDispatcher>();
builder.Services.AddSingleton<ICsvImportProgressBroadcaster, CsvImportProgressBroadcaster>();
builder.Services.AddHostedService<CsvImportCleanupWorker>();

if (builder.Environment.IsDevelopment())
{
    var cosmosConnectionString = builder.Configuration.GetConnectionString(ResourceNames.ContactManagementDb);
    if (!string.IsNullOrEmpty(cosmosConnectionString))
    {
        builder.Services.AddSingleton(_ => new CosmosClient(cosmosConnectionString, new CosmosClientOptions
        {
            AllowBulkExecution = true,
            ConnectionMode = ConnectionMode.Gateway,
            LimitToEndpoint = true,
            MaxRetryAttemptsOnRateLimitedRequests = 20,
            MaxRetryWaitTimeOnRateLimitedRequests = TimeSpan.FromSeconds(60),
            HttpClientFactory = () => new HttpClient(new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
            })
        }));
    }
}

builder.Services.AddOpenApi();
builder.Services.AddEndpoints(typeof(IContactManagementApiMarker));
builder.Services.AddGrpc();
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(IContactManagementApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, builder =>
{
    builder.Config.GroupId = "contact-events-indexer";
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka);

builder.AddElasticsearchClient(ResourceNames.Elasticsearch);

// Event type resolver — explicitly register only events this service consumes from Kafka.
builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<ContactCreatedDomainEvent>();
    resolver.Register<ContactUpdatedDomainEvent>();
    resolver.Register<ContactDeletedDomainEvent>();
    resolver.Register<ContactImportJobQueuedEvent>();
    return resolver;
});

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

// Register all IEventIndex implementations in this assembly
builder.Services.AddElasticsearchIndexes(typeof(IContactManagementApiMarker));

// Use the shared Kafka indexer; get topic from config
builder.Services.AddKafkaEventsHandler(TopicNames.ContactEvents);

var kafkaConnectionString = builder.Configuration.GetConnectionString(ResourceNames.Kafka);
if (!string.IsNullOrWhiteSpace(kafkaConnectionString))
{
    builder.Services.AddKafkaEventsHandler(
        kafkaConnectionString,
        groupId: "contact-import-events-consumer",
        topicName: TopicNames.ContactImportEvents);
}

builder.Services.AddAkka("ContactImportSystem", akkaBuilder =>
{
    akkaBuilder.WithActors((system, registry, resolver) =>
    {
        var coordinator = system.ActorOf(
            resolver.Props<ImportCoordinatorActor>(),
            "import-coordinator");
        registry.Register<ImportCoordinatorActor>(coordinator);
    });
});

var app = builder.Build();

await app.EnsureElasticsearchIndexesAsync();

app.UseAuthentication();
app.UseTenantContext();
app.UseAuthorization();
app.MapDefaultEndpoints();
app.MapEndpoints();
app.MapGrpcService<InboxHero.ContactManagementApi.Grpc.Services.ContactExportGrpcService>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapGrpcService<InboxHero.ContactManagementApi.Grpc.Services.ContactSeedGrpcService>();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<ContactManagementDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    logger.LogInformation("Ensuring Cosmos DB database and 'Contacts' container are created...");
    try
    {
        await dbContext.Database.EnsureCreatedAsync();
        logger.LogInformation("Cosmos DB database and 'Contacts' container ensured successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while ensuring Cosmos DB database and 'Contacts' container creation. Application might not function correctly.");
    }

    try
    {
        var vectorDbContext = scope.ServiceProvider.GetRequiredService<CsvColumnVectorDbContext>();
        var embeddingGenerator = scope.ServiceProvider.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>();
        await CsvVectorSeedInitializer.EnsureInitializedAsync(vectorDbContext, embeddingGenerator, logger);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while ensuring PostgreSQL pgvector CSV column mappings database.");
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.Run();
