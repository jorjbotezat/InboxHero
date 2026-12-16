var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Add(CampaignServiceJsonContext.Default);
    options.SerializerOptions.TypeInfoResolverChain.Add(SharedContractsJsonContext.Default);
});

// Redis for caching campaign contacts
builder.AddRedisClient("redis");

builder.Services.AddSingleton<PublishDomainEventInterceptor>();

// SQL Server DbContext
builder.Services.AddDbContextPool<CampaignDbContext>((sp, options) =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString(ResourceNames.CampaignDb)!);
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

// MediatR
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(ICampaignServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    // Only register events this service actually handles from Kafka consumers.
    // CampaignService publishes campaign lifecycle events to campaigns-events and receives
    // them back — those self-echo events are intentionally NOT registered so they are
    // silently skipped instead of requiring no-op passthrough handlers.
    resolver.Register<CampaignStartingDomainEvent>(); // from ScheduledCampaignTriggerWorker → campaigns-events
    resolver.Register<CampaignEmailsCompletedEvent>(); // from EmailSendingService → email-events
    resolver.Register<CampaignFailedEvent>(); // from EmailSendingService → email-events
    return resolver;
});

builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, builder =>
{
    builder.Config.GroupId = "campaigns-events";
    builder.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka, settings =>
{
    settings.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

builder.Services.AddKafkaEventsHandler(TopicNames.CampaignEvents);

builder.Services.AddKafkaEventsHandler(
    builder.Configuration.GetConnectionString(ResourceNames.Kafka)!,
    groupId: "campaign-email-events-consumer",
    topicName: TopicNames.EmailEvents);

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<SqlOutboxProcessor<CampaignDbContext>>(
        sp, TopicNames.CampaignEvents));

builder.Services.AddHostedService<SqlOutboxCleaner<CampaignDbContext>>();
builder.Services.AddHostedService<ScheduledCampaignTriggerWorker>();

builder.Services.AddGrpcClient<ListSegmentContactsService.ListSegmentContactsServiceClient>(client =>
    client.Address = new Uri($"https://{ResourceNames.Services.SegmentationService}"));

builder.Services.AddGrpcClient<GetSegmentService.GetSegmentServiceClient>(client =>
    client.Address = new Uri($"https://{ResourceNames.Services.SegmentationService}"));

builder.Services.AddGrpcClient<GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceClient>(client =>
    client.Address = new Uri($"https://{ResourceNames.Services.EmailTemplateService}"));

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

// Endpoints
builder.Services.AddEndpoints(typeof(ICampaignServiceApiMarker));

builder.Services.AddOpenApi();

builder.Services.AddGrpc();

var app = builder.Build();

app.UseAuthentication();
app.UseTenantContext();
app.UseAuthorization();

app.MapDefaultEndpoints();
app.MapEndpoints();
app.MapGrpcService<CampaignGrpcService>(); // internal only — not exposed via API gateway

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<CampaignDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    logger.LogInformation("Ensuring SQL Server database and running migrations...");
    try
    {
        await dbContext.Database.MigrateAsync();
        logger.LogInformation("SQL Server database migrations completed successfully.");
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
