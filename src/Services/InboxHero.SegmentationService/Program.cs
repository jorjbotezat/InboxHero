using InboxHero.SegmentationService;
using InboxHero.Shared.Ef;
using InboxHero.Shared.Kafka;
using InboxHero.Shared.Outbox;

using Microsoft.Azure.Cosmos;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddSingleton<PublishDomainEventInterceptor>();

builder.Services.AddDbContextPool<SegmentationServiceDbContext>((sp, options) =>
{
    options.UseCosmos(builder.Configuration.GetConnectionString("inboxHero-SegmentationServicedb")!, "InboxHero.Segmentation", (op) =>
    {
        op.ConnectionMode(ConnectionMode.Gateway);
        op.LimitToEndpoint(true);
    });
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

builder.Services.AddEndpoints(typeof(ISegmentationServiceApiMarker));
builder.Services.AddMediatR(config => config.RegisterServicesFromAssembly(typeof(ISegmentationServiceApiMarker).Assembly));
builder.Services.AddScoped<ISegmentRepository, SegmentRepository>();

builder.AddElasticsearchClient("elasticsearch");

// Kafka consumer for this service (distinct group id to avoid competing with other services)
builder.AddKafkaConsumer<string, string>("kafka", builder =>
{
    builder.Config.GroupId = "segmentation-contact-events-consumer";
});

// Minimal resolver; register the event contracts this service needs to handle
builder.Services.AddSingleton(_ => new OutboxEventTypeResolver());

// Use the shared Kafka indexer; same topic
builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaOutboxEventsHandler>(
        sp, "contact-events"));

builder.Services.AddOpenApi();

var app = builder.Build();

app.MapDefaultEndpoints();
app.MapEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<SegmentationServiceDbContext>();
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

app.UseHttpsRedirection();

app.Run();
