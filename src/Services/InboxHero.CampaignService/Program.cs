using InboxHero.CampaignService.Events;
using InboxHero.CampaignService.Grpc.Services;
using InboxHero.SegmentationService.Grpc.Protos.Segments;
using InboxHero.Shared.Kafka;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Redis for caching campaign contacts
builder.AddRedisClient("redis");

builder.Services.AddSingleton<PublishDomainEventInterceptor>();

// SQL Server DbContext
builder.Services.AddDbContextPool<CampaignDbContext>((sp, options) =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("inboxHero-CampaignDb")!);
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

// Repositories
builder.Services.AddScoped<ICampaignRepository, CampaignRepository>();

// MediatR
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(ICampaignServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<CampaignStartingDomainEvent>();
    return resolver;
});

builder.AddKafkaConsumer<string, string>("kafka", builder =>
{
    builder.Config.GroupId = "campaigns-events";
});

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaEventsHandler>(
        sp, "campaigns-events"));


builder.Services.AddGrpcClient<ListSegmentContactsService.ListSegmentContactsServiceClient>(client =>
    client.Address = new Uri("https://inboxhero-segmentationservice"));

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
