var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Add(JourneyServiceJsonContext.Default);
    options.SerializerOptions.TypeInfoResolverChain.Add(SharedContractsJsonContext.Default);
});

builder.AddRedisClient(ResourceNames.Redis);

builder.Services.AddSingleton<PublishDomainEventInterceptor>();
builder.Services.AddSingleton<JourneyMetrics>();

builder.Services.AddDbContextPool<JourneyDbContext>((sp, options) =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString(ResourceNames.JourneyDb)!);
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(IJourneyServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.Services.AddSingleton(_ =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<ContactCreatedDomainEvent>();
    resolver.Register<ContactUpdatedDomainEvent>();
    resolver.Register<ContactDeletedDomainEvent>();
    resolver.Register<CampaignCompletedDomainEvent>();
    resolver.Register<EmailSentEvent>();
    resolver.Register<EmailFailedEvent>();
    resolver.Register<AnalyticsEventIngested>();
    return resolver;
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka, settings =>
{
    settings.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

var kafkaConnectionString = builder.Configuration.GetConnectionString(ResourceNames.Kafka);
if (!string.IsNullOrWhiteSpace(kafkaConnectionString))
{
    builder.Services.AddKafkaEventsHandler(
        kafkaConnectionString,
        groupId: "journey-contact-events-consumer",
        topicName: TopicNames.ContactEvents);

    builder.Services.AddKafkaEventsHandler(
        kafkaConnectionString,
        groupId: "journey-campaign-events-consumer",
        topicName: TopicNames.CampaignEvents);

    builder.Services.AddKafkaEventsHandler(
        kafkaConnectionString,
        groupId: "journey-email-events-consumer",
        topicName: TopicNames.EmailEvents);

    builder.Services.AddKafkaEventsHandler(
        kafkaConnectionString,
        groupId: "journey-analytics-events-consumer",
        topicName: TopicNames.AnalyticsEvents);
}

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<SqlOutboxProcessor<JourneyDbContext>>(
        sp, TopicNames.JourneyEvents));
builder.Services.AddHostedService<SqlOutboxCleaner<JourneyDbContext>>();
builder.Services.AddHostedService<JourneyWakeWorker>();

builder.Services.AddGrpcClient<JourneyCampaignsService.JourneyCampaignsServiceClient>(c =>
    c.Address = new Uri($"https://{ResourceNames.Services.CampaignService}"));
builder.Services.AddGrpcClient<GetSegmentService.GetSegmentServiceClient>(c =>
    c.Address = new Uri($"https://{ResourceNames.Services.SegmentationService}"));
builder.Services.AddGrpcClient<ListSegmentContactsService.ListSegmentContactsServiceClient>(c =>
    c.Address = new Uri($"https://{ResourceNames.Services.SegmentationService}"));
builder.Services.AddGrpcClient<JourneyEngagementService.JourneyEngagementServiceClient>(c =>
    c.Address = new Uri($"https://{ResourceNames.Services.AnalyticsService}"));
builder.Services.AddGrpcClient<ContactLookupService.ContactLookupServiceClient>(c =>
    c.Address = new Uri($"https://{ResourceNames.Services.ContactManagementService}"));

builder.Services.AddScoped<IJourneyExternalClients, GrpcJourneyExternalClients>();
builder.Services.AddScoped<IJourneyEmailBatchDispatcher, RedisJourneyEmailBatchDispatcher>();
builder.Services.AddScoped<IJourneyEnrollmentRunner, JourneyEnrollmentRunner>();
builder.Services.AddScoped<IJourneyHistoryReader, SqlJourneyHistoryReader>();
builder.Services.AddScoped<IJourneyMetricsSnapshotBuilder, JourneyMetricsSnapshotBuilder>();
builder.Services.AddScoped<SegmentTriggerMatcher>();

builder.Services.AddSingleton<IJourneyMetricsBroadcaster, JourneyMetricsBroadcaster>();

builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);
builder.Services.AddEndpoints(typeof(IJourneyServiceApiMarker));
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseAuthentication();
app.UseTenantContext();
app.UseAuthorization();

app.MapDefaultEndpoints();
app.MapEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

if (await app.ApplyMigrationsAsync<JourneyDbContext>(args))
{
    return;
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

await app.RunAsync();
