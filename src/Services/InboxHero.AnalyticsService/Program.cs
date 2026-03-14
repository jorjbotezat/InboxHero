using InboxHero.AnalyticsService.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.AddRedisClient("redis");

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, config =>
{
    config.Config.GroupId = "analytics-events-consumer";
    config.Config.AutoOffsetReset = Confluent.Kafka.AutoOffsetReset.Earliest;
});

builder.AddKeyedKafkaConsumer<string, string>("campaign-events-consumer", settings =>
{
    settings.ConnectionString = builder.Configuration.GetConnectionString(ResourceNames.Kafka);
    settings.Config.GroupId = "analytics-campaign-snapshot";
    settings.Config.AutoOffsetReset = Confluent.Kafka.AutoOffsetReset.Earliest;
});

builder.AddKeyedKafkaConsumer<string, string>("email-events-consumer", settings =>
{
    settings.ConnectionString = builder.Configuration.GetConnectionString(ResourceNames.Kafka);
    settings.Config.GroupId = "analytics-email-events-consumer";
    settings.Config.AutoOffsetReset = Confluent.Kafka.AutoOffsetReset.Earliest;
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka);

builder.Services.AddDbContextPool<AnalyticsDbContext>(options =>
{
    options.UseNpgsql(builder.Configuration.GetConnectionString(ResourceNames.AnalyticsDb)!);
});

builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(IAnalyticsServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.RegisterFromAssembly(typeof(IAnalyticsServiceApiMarker).Assembly);
    resolver.Register<AnalyticsEventIngested>();
    resolver.Register<EmailSentEvent>();
    resolver.Register<EmailFailedEvent>();
    return resolver;
});

builder.Services.AddOpenApi();

builder.Services.AddSingleton<TrackingUrlSigner>();
builder.Services.AddEndpoints(typeof(IAnalyticsServiceApiMarker));

builder.Services.AddHostedService<MaterializedViewRefreshService>();

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<NpgsqlOutboxProcessor<AnalyticsDbContext>>(
        sp, TopicNames.AnalyticsEvents));

builder.Services.AddHostedService<SqlOutboxCleaner<AnalyticsDbContext>>();

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaEventsHandler>(
        sp, TopicNames.AnalyticsEvents));

builder.Services.AddHostedService(sp =>
{
    var campaignConsumer = sp.GetRequiredKeyedService<Confluent.Kafka.IConsumer<string, string>>("campaign-events-consumer");
    return ActivatorUtilities.CreateInstance<KafkaEventsHandler>(
        sp,
        campaignConsumer,
        TopicNames.CampaignEvents);
});

builder.Services.AddHostedService(sp =>
{
    var emailEventsConsumer = sp.GetRequiredKeyedService<Confluent.Kafka.IConsumer<string, string>>("email-events-consumer");
    return ActivatorUtilities.CreateInstance<KafkaEventsHandler>(
        sp,
        emailEventsConsumer,
        TopicNames.EmailEvents);
});

var app = builder.Build();

app.MapDefaultEndpoints();
app.MapEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    logger.LogInformation("Ensuring PostgreSQL database and running migrations...");
    try
    {
        await dbContext.Database.MigrateAsync();
        logger.LogInformation("PostgreSQL database migrations completed successfully.");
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

app.Run();
