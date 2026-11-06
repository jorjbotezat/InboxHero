using Microsoft.Azure.Cosmos;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Add(InboxHero.ContactManagementApi.Serialization.ContactManagementJsonContext.Default);
    options.SerializerOptions.TypeInfoResolverChain.Add(SharedContractsJsonContext.Default);
});

builder.Services.AddSingleton<PublishDomainEventInterceptor>();

builder.Services.AddDbContextPool<ContactManagementDbContext>((sp, options) =>
{
    options.UseCosmos(builder.Configuration.GetConnectionString(ResourceNames.ContactManagementDb)!, ResourceNames.CosmosDatabase.Contacts, (op) =>
    {
        op.ConnectionMode(ConnectionMode.Gateway);
        op.LimitToEndpoint(true);
    });
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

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
    return resolver;
});

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

// Register all IEventIndex implementationsin this assembly
builder.Services.AddElasticsearchIndexes(typeof(IContactManagementApiMarker));

// Use the shared Kafka indexer; get topic from config
builder.Services.AddKafkaEventsHandler(TopicNames.ContactEvents);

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
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.Run();
