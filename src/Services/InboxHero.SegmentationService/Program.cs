var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Add(SegmentationServiceJsonContext.Default);
    options.SerializerOptions.TypeInfoResolverChain.Add(SharedContractsJsonContext.Default);
});

builder.Services.AddSingleton<PublishDomainEventInterceptor>();

builder.Services.AddDbContextPool<SegmentationServiceDbContext>((sp, options) =>
{
    options.UseCosmos(builder.Configuration.GetConnectionString(ResourceNames.SegmentationDb)!, ResourceNames.CosmosDatabase.Segmentation, op =>
    {
        op.ConnectionMode(ConnectionMode.Gateway);
        op.LimitToEndpoint(true);
    });
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

// PostgreSQL pgvector store for self-learning segment prompt few-shot examples
var vectorDbConnectionString = builder.Configuration.GetConnectionString(ResourceNames.SegmentationVectorDb);
var effectiveVectorConnectionString = !string.IsNullOrWhiteSpace(vectorDbConnectionString)
    ? vectorDbConnectionString
    : "Host=localhost;Database=segmentation_vectors";
var vectorDataSourceBuilder = new NpgsqlDataSourceBuilder(effectiveVectorConnectionString);
vectorDataSourceBuilder.UseVector();
var vectorDataSource = vectorDataSourceBuilder.Build();
builder.Services.AddSingleton(vectorDataSource);

builder.Services.AddDbContextPool<SegmentationVectorDbContext>(options =>
{
    options.UseNpgsql(vectorDataSource, npgsql => npgsql.UseVector());
});

builder.Services.AddGeminiAi(builder.Configuration);
builder.Services.AddScoped<ISegmentPromptMemoryService, SegmentPromptMemoryService>();
builder.Services.AddScoped<ISegmentCriteriaAiGenerator, SegmentCriteriaAiGenerator>();

builder.Services.AddGrpcClient<CampaignTargets.CampaignTargetsClient>(client =>
    client.Address = new Uri($"https://{ResourceNames.Services.AnalyticsService}"));
builder.Services.AddGrpcClient<ContactSchemaGrpc.ContactSchemaGrpcClient>(client =>
    client.Address = new Uri($"https://{ResourceNames.Services.ContactManagementService}"));

builder.Services.AddEndpoints(typeof(ISegmentationServiceApiMarker));
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(ISegmentationServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

// Domain service for Elasticsearch search coordination
builder.Services.AddScoped<ISegmentSearchService, SegmentSearchService>();

// Register Elasticsearch query strategies
var strategyType = typeof(ICriteriaQueryStrategy);

strategyType.Assembly.GetTypes()
    .Where(t => strategyType.IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract)
    .ToList()
    .ForEach(t => builder.Services.AddSingleton(strategyType, t));

builder.Services.AddSingleton<CriteriaQueryStrategyResolver>();
builder.Services.AddSingleton<ElasticQueryFactory>();

builder.AddElasticsearchClient("elasticsearch");
builder.AddKeyedAzureBlobServiceClient(ResourceNames.ExportStorage);

builder.Services.AddInboxHeroExports(builder.Configuration, "segments");
builder.Services.AddSingleton(_ => Channel.CreateBounded<SegmentExportWorkItem>(
    new BoundedChannelOptions(100)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
        SingleWriter = false
    }));
builder.Services.AddHostedService<SegmentCsvExportWorker>();

builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, b =>
{
    b.Config.GroupId = "segmentation-contact-events-consumer";
    b.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka, settings =>
{
    settings.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

builder.Services.AddSingleton(_ =>
{
    var resolver = new OutboxEventTypeResolver();
    return resolver;
});

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

// Use AddKafkaEventsHandler(not AddHostedService) to avoid TryAddEnumerable deduplication.
builder.Services.AddKafkaEventsHandler(TopicNames.ContactEvents);

builder.Services.AddKafkaEventsHandler(
    builder.Configuration.GetConnectionString(ResourceNames.Kafka)!,
    groupId: "segment-events-consumer",
    topicName: TopicNames.SegmentEvents);

builder.Services.AddOpenApi();

builder.Services.AddGrpc();

var app = builder.Build();

app.UseAuthentication();
app.UseTenantContext();
app.UseAuthorization();
app.MapDefaultEndpoints();
app.MapEndpoints();
app.MapGrpcService<SegmentContactsGrpcService>();
app.MapGrpcService<GetSegmentGrpcService>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapGrpcService<InboxHero.SegmentationService.Grpc.Services.SegmentSeedGrpcService>();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<SegmentationServiceDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    logger.LogInformation("Ensuring Cosmos DB database and 'Segments' container are created...");
    try
    {
        await dbContext.Database.EnsureCreatedAsync();
        logger.LogInformation("Cosmos DB database and 'Segments' container ensured successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error ensuring Cosmos DB database / 'Segments' container.");
    }

    try
    {
        var vectorDbContext = scope.ServiceProvider.GetRequiredService<SegmentationVectorDbContext>();
        var embeddingGenerator = scope.ServiceProvider.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>();
        await SegmentPromptVectorSeedInitializer.EnsureInitializedAsync(vectorDbContext, embeddingGenerator, logger);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error ensuring PostgreSQL pgvector segment prompt vectors database.");
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

await app.RunAsync();
