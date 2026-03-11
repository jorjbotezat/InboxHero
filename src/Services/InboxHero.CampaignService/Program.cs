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
    resolver.RegisterFromAssembly(typeof(ICampaignServiceApiMarker).Assembly);
    return resolver;
});

builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, builder =>
{
    builder.Config.GroupId = "campaigns-events";
});

// Keyed consumer for email-events — separate group so offset tracking is independent
builder.AddKeyedKafkaConsumer<string, string>("email-events-consumer", settings =>
{
    settings.ConnectionString = builder.Configuration.GetConnectionString(ResourceNames.Kafka);
    settings.Config.GroupId = "campaign-email-events-consumer";
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka);

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaEventsHandler>(
        sp, TopicNames.CampaignEvents));

builder.Services.AddHostedService(sp =>
{
    var emailEventsConsumer = sp.GetRequiredKeyedService<Confluent.Kafka.IConsumer<string, string>>("email-events-consumer");
    return ActivatorUtilities.CreateInstance<KafkaEventsHandler>(
        sp, emailEventsConsumer, TopicNames.EmailEvents);
});

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<SqlOutboxProcessor<CampaignDbContext>>(
        sp, TopicNames.CampaignEvents));

builder.Services.AddHostedService<SqlOutboxCleaner<CampaignDbContext>>();

builder.Services.AddGrpcClient<ListSegmentContactsService.ListSegmentContactsServiceClient>(client =>
    client.Address = new Uri($"https://{ResourceNames.Services.SegmentationService}"));

builder.Services.AddGrpcClient<GetSegmentService.GetSegmentServiceClient>(client =>
    client.Address = new Uri($"https://{ResourceNames.Services.SegmentationService}"));

builder.Services.AddGrpcClient<GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceClient>(client =>
    client.Address = new Uri($"https://{ResourceNames.Services.EmailTemplateService}"));

// Endpoints
builder.Services.AddEndpoints(typeof(ICampaignServiceApiMarker));

builder.Services.AddOpenApi();

builder.Services.AddGrpc();

var app = builder.Build();

app.MapDefaultEndpoints();
app.MapEndpoints();
app.MapGrpcService<CampaignGrpcService>();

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

app.Run();
