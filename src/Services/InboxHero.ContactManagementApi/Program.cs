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

// Azure Blob Storage for import files
builder.Services.AddSingleton(new Azure.Storage.Blobs.BlobServiceClient(
    builder.Configuration.GetConnectionString(ResourceNames.TemplateStorage)));
builder.Services.AddSingleton<IImportBlobStorage, ImportBlobStorage>();

// Import processing background service (Channel-backed)
// The channel carries ImportJobQueueItem (JobId + TenantId) so the background
// service can issue a partition-key-scoped Cosmos DB query instead of a
// cross-partition fan-out.
var importChannel = System.Threading.Channels.Channel.CreateUnbounded<InboxHero.ContactManagementApi.Infrastructure.Import.ImportJobQueueItem>(
    new System.Threading.Channels.UnboundedChannelOptions { SingleReader = true });
builder.Services.AddSingleton(importChannel);
builder.Services.AddSingleton<ImportProcessingService>();
builder.Services.AddSingleton<IImportJobQueue>(sp => sp.GetRequiredService<ImportProcessingService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<ImportProcessingService>());

// Event type resolver — explicitly register only events this service consumes from Kafka.
builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<ContactCreatedIntegrationEvent>();
    resolver.Register<ContactUpdatedIntegrationEvent>();
    resolver.Register<ContactDeletedDomainEvent>();
    resolver.Register<ContactSchemaCreatedDomainEvent>();
    resolver.Register<ContactSchemaUpdatedDomainEvent>();
    resolver.Register<ImportJobStartedDomainEvent>();
    resolver.Register<ImportJobCompletedDomainEvent>();
    resolver.Register<ImportJobFailedDomainEvent>();
    resolver.Register<TenantCreatedEvent>();
    return resolver;
});

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

// Register all IEventIndex implementationsin this assembly
builder.Services.AddElasticsearchIndexes(typeof(IContactManagementApiMarker));

// Use the shared Kafka indexer; get topic from config
builder.Services.AddKafkaEventsHandler(TopicNames.ContactEvents);

builder.Services.AddKafkaEventsHandler(
    builder.Configuration.GetConnectionString(ResourceNames.Kafka)!,
    groupId: "contact-tenant-events-consumer",
    topicName: TopicNames.TenantEvents);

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
