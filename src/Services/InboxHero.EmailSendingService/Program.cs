var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(ResourceNames.AppConfiguration)))
{
    builder.AddAzureAppConfiguration(
        ResourceNames.AppConfiguration,
        configureOptions: options =>
        {
            options.Select("*");
            options.ConfigureRefresh(refresh =>
            {
                refresh.Register("EmailSending:Sentinel", refreshAll: true)
                       .SetRefreshInterval(TimeSpan.FromSeconds(5));
            });
            options.UseFeatureFlags(featureFlagOptions =>
            {
                featureFlagOptions.SetRefreshInterval(TimeSpan.FromSeconds(5));
            });
        });
    builder.Services.AddAzureAppConfiguration();
}
builder.Services.AddFeatureManagement();
if (AppConfigurationBootstrapHostedService.ShouldBootstrapDefaults(builder.Configuration, builder.Environment))
{
    builder.Services.AddHostedService<AppConfigurationBootstrapHostedService>();
}
builder.Services.AddSingleton<EmailSendingMetrics>();

// Configure minimum threadpool threads to prevent starvation during high-throughput burst completions
ThreadPool.SetMinThreads(100, 100);

builder.AddRedisClient(ResourceNames.Redis, configureOptions: options =>
{
    options.SyncTimeout = 15000;
    options.AsyncTimeout = 15000;
});

builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, settings =>
{
    settings.Config.GroupId = "email-sending-consumer";
    settings.Config.EnableAutoCommit = false;
    settings.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka, settings =>
{
    // Batch up to 5ms worth of produce calls before flushing.
    // At pool=50 / ~3,000 events per second this yields ~15 events per batch,
    // cutting produce requests by ~15× with negligible latency impact.
    settings.Config.LingerMs = 5;
    settings.Config.BatchNumMessages = 1000;
    settings.Config.CompressionType = CompressionType.Lz4;
    settings.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(IEmailSendingServiceMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<CampaignStartedDomainEvent>();
    resolver.Register<CampaignPausedDomainEvent>();
    resolver.Register<CampaignResumedDomainEvent>();
    resolver.Register<CampaignCancelledDomainEvent>();
    resolver.Register<JourneyEmailBatchQueuedEvent>();
    return resolver;
});

builder.Services.Configure<EmailSendingSettings>(builder.Configuration.GetSection("EmailSending"));
builder.Services.AddSingleton<TrackingUrlSigner>();
#pragma warning disable EXTEXP0001
builder.Services.AddGrpcClient<InboxHero.AnalyticsService.Grpc.TrackingSimulation.TrackingSimulationClient>(o =>
{
    o.Address = new($"https://{ResourceNames.Services.AnalyticsService}");
})
.RemoveAllResilienceHandlers()
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    EnableMultipleHttp2Connections = true,
    PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2)
});
#pragma warning restore EXTEXP0001
builder.Services.AddGrpcClient<JourneyCampaignsService.JourneyCampaignsServiceClient>(o =>
{
    o.Address = new($"https://{ResourceNames.Services.CampaignService}");
});
builder.Services.AddSingleton<IJourneyStepCacheHydrator, GrpcJourneyStepCacheHydrator>();
builder.Services.AddSingleton<IRedisContactRepository, RedisContactRepository>();
builder.Services.AddSingleton<TemplateFieldReplacer>();
builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("Smtp"));
builder.Services.AddSingleton<IValidateOptions<SmtpSettings>, SmtpSettingsValidator>();
builder.Services.AddSingleton<IEmailSmtpClientFactory, MailKitEmailSmtpClientFactory>();
builder.Services.AddSingleton<IEmailEventPublisher, KafkaEmailEventPublisher>();

builder.Services.AddKafkaEventsHandler(TopicNames.CampaignEvents);

var kafkaConnectionString = builder.Configuration.GetConnectionString(ResourceNames.Kafka);
if (!string.IsNullOrWhiteSpace(kafkaConnectionString))
{
    builder.Services.AddKafkaEventsHandler(
        kafkaConnectionString,
        groupId: "email-sending-journey-events-consumer",
        topicName: TopicNames.JourneyEvents);
}

builder.Services.AddAkka("EmailSendingSystem", akkaBuilder =>
{
    akkaBuilder.WithActors((system, registry, resolver) =>
    {
        var tenantCoordinator = system.ActorOf(
            resolver.Props<TenantCoordinatorActor>(),
            "tenant-coordinator");
        registry.Register<TenantCoordinatorActor>(tenantCoordinator);

        var journeyBatchCoordinator = system.ActorOf(
            resolver.Props<JourneyBatchCoordinatorActor>(),
            "journey-batch-coordinator");
        registry.Register<JourneyBatchCoordinatorActor>(journeyBatchCoordinator);
    });
});

// Shared circuit breaker — tracks SMTP server health across all EmailSenderActor instances.
// maxFailures=10: allows ~20% of the pool (50 actors) to fail before declaring the server
// unhealthy. The original value of 5 was too aggressive for a pool this size — a single
// brief Mailpit restart would trip it and halt all sends for the 60s resetTimeout.
// Intentionally shared: this service targets a single SMTP server. If multiple SMTP
// endpoints are introduced, each should get its own CircuitBreaker instance.
// Registered after AddAkka so the ActorSystem is available in the factory.
builder.Services.AddSingleton(sp =>
{
    var system = sp.GetRequiredService<ActorSystem>();
    return new Akka.Pattern.CircuitBreaker(
        system.Scheduler,
        maxFailures: 10,
        callTimeout: TimeSpan.FromSeconds(30),
        resetTimeout: TimeSpan.FromSeconds(60));
});

var app = builder.Build();

app.MapDefaultEndpoints();

await app.RunAsync();
