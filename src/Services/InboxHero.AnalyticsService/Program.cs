var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.AddRedisDistributedCache(ResourceNames.Redis);
builder.AddKeyedAzureBlobServiceClient(ResourceNames.ExportStorage);
builder.Services.AddHybridCache();

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AnalyticsJsonContext.Default);
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, config =>
{
    config.Config.GroupId = "analytics-events-consumer";
    config.Config.AutoOffsetReset = Confluent.Kafka.AutoOffsetReset.Earliest;
    config.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka, settings =>
{
    settings.Config.LingerMs = 5;
    settings.Config.BatchNumMessages = 1000;
    settings.Config.CompressionType = CompressionType.Lz4;
    settings.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

var analyticsConnectionString = builder.Configuration.GetConnectionString(ResourceNames.AnalyticsDb);
var effectiveAnalyticsConnectionString = !string.IsNullOrWhiteSpace(analyticsConnectionString)
    ? analyticsConnectionString
    : "Host=localhost;Database=analytics";
var analyticsDataSourceBuilder = new NpgsqlDataSourceBuilder(effectiveAnalyticsConnectionString);
analyticsDataSourceBuilder.UseVector();
var analyticsDataSource = analyticsDataSourceBuilder.Build();
builder.Services.AddSingleton(analyticsDataSource);

builder.Services.AddDbContextPool<AnalyticsDbContext>(options =>
{
    options.UseNpgsql(analyticsDataSource, npgsqlOptions => npgsqlOptions.UseVector());
});

builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(IAnalyticsServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<AnalyticsEventIngested>();
    resolver.Register<CampaignStartedDomainEvent>();
    resolver.Register<EmailSentEvent>();
    resolver.Register<EmailFailedEvent>();
    resolver.Register<CampaignEmailsCompletedEvent>();
    return resolver;
});

builder.Services.AddOpenApi();

builder.Services.AddSingleton<TrackingUrlSigner>();
builder.Services.AddSingleton<ITrackingMetadataCache, TrackingMetadataCache>();
builder.Services.AddSingleton<ITrackingEventPublisher, KafkaTrackingEventPublisher>();
builder.Services.AddSingleton<CampaignMetricsBroadcaster>();
builder.Services.AddSingleton<ICampaignMetricsBroadcaster>(sp => sp.GetRequiredService<CampaignMetricsBroadcaster>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<CampaignMetricsBroadcaster>());
builder.Services.AddEndpoints(typeof(IAnalyticsServiceApiMarker));
builder.Services.AddGrpc();

builder.Services.AddGeminiAi(builder.Configuration);

builder.Services.AddSingleton<IMaterializedViewRefresher, MaterializedViewRefresher>();
builder.Services.AddScoped<ICampaignMetricsSnapshotReader, CampaignMetricsSnapshotReader>();
builder.Services.AddScoped<ICampaignExecutiveSummaryGenerator, CampaignExecutiveSummaryGenerator>();
builder.Services.AddSingleton<ICampaignExecutiveSummaryQueue, CampaignExecutiveSummaryQueue>();
builder.Services.AddHostedService<CampaignExecutiveSummaryWorker>();
builder.Services.AddSingleton<ICampaignRecipientPersistenceQueue, CampaignRecipientPersistenceQueue>();
builder.Services.AddHostedService<CampaignRecipientPersistenceWorker>();
builder.Services.AddHostedService<MaterializedViewRefreshService>();

builder.Services.AddInboxHeroExports(builder.Configuration, "analytics");
builder.Services.AddSingleton(Channel.CreateBounded<CampaignExcelExportWorkItem>(
    new BoundedChannelOptions(64)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true
    }));
builder.Services.AddScoped<ICampaignExcelWorkbookBuilder, CampaignExcelWorkbookBuilder>();
builder.Services.AddHostedService<CampaignExcelExportWorker>();

var kafkaConnectionString = builder.Configuration.GetConnectionString(ResourceNames.Kafka)!;

// Register micro-batched high-throughput Kafka consumers for EmailEvents and AnalyticsEvents
builder.Services.AddSingleton<IHostedService>(sp =>
    new BatchAnalyticsEventsConsumer(
        kafkaConnectionString,
        groupId: "analytics-email-events-consumer",
        topicName: TopicNames.EmailEvents,
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<ILogger<BatchAnalyticsEventsConsumer>>(),
        sp.GetService<IProducer<string, string>>(),
        broadcaster: sp.GetRequiredService<ICampaignMetricsBroadcaster>(),
        summaryQueue: sp.GetRequiredService<ICampaignExecutiveSummaryQueue>()));

builder.Services.AddSingleton<IHostedService>(sp =>
    new BatchAnalyticsEventsConsumer(
        kafkaConnectionString,
        groupId: "analytics-events-consumer",
        topicName: TopicNames.AnalyticsEvents,
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<ILogger<BatchAnalyticsEventsConsumer>>(),
        sp.GetService<IProducer<string, string>>(),
        broadcaster: sp.GetRequiredService<ICampaignMetricsBroadcaster>()));

// Low-volume campaign snapshot events handler
builder.Services.AddKafkaEventsHandler(
    kafkaConnectionString,
    groupId: "analytics-campaign-snapshot",
    topicName: TopicNames.CampaignEvents);

var app = builder.Build();

app.UseAuthentication();
app.UseTenantContext();
app.UseAuthorization();
app.MapDefaultEndpoints();
app.MapEndpoints();
app.MapGrpcService<InboxHero.AnalyticsService.Grpc.Services.CampaignTargetsGrpcService>();
app.MapGrpcService<InboxHero.AnalyticsService.Grpc.Services.EngagementGrpcService>();

if (app.Environment.IsDevelopment())
{
    app.MapGrpcService<InboxHero.AnalyticsService.Grpc.Services.TrackingSimulationGrpcService>();
    app.MapOpenApi();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    logger.LogInformation("Ensuring PostgreSQL database and running migrations...");
    try
    {
        await dbContext.Database.MigrateAsync();
        logger.LogInformation("PostgreSQL database migrations completed successfully.");

        var embeddingGenerator = scope.ServiceProvider.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>();
        await CampaignSnapshotEmbeddingBackfillInitializer.BackfillMissingEmbeddingsAsync(dbContext, embeddingGenerator, logger);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error running database migrations.");
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

await app.RunAsync();
