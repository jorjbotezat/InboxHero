using InboxHero.Shared.ElasticSearch;
using InboxHero.Shared.Kafka;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddSingleton<PublishDomainEventInterceptor>();

builder.Services.AddDbContextPool<ContactManagementDbContext>((sp, options) =>
{
    options.UseCosmos(builder.Configuration.GetConnectionString("inboxHero-ContactManagementdb")!, "InboxHero.ContactsApi", (op) =>
    {
        op.ConnectionMode(ConnectionMode.Gateway);
        op.LimitToEndpoint(true);
    });
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

builder.Services.AddOpenApi();
builder.Services.AddEndpoints(typeof(IContactManagementApiMarker));
builder.Services.AddMediatR(config => config.RegisterServicesFromAssembly(typeof(IContactManagementApiMarker).Assembly));
builder.Services.AddScoped<IContactRepository, ContactRepository>();

builder.AddKafkaConsumer<string, string>("kafka", builder =>
{
    builder.Config.GroupId = "contact-events-indexer";
});

builder.AddElasticsearchClient("elasticsearch");

// Event type resolver registrations for this service
builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<ContactCreatedDomainEvent>();
    resolver.Register<ContactDeletedDomainEvent>();
    resolver.Register<ContactUpdatedDomainEvent>();
    return resolver;
});

// Register all IEventIndex implementations in this assembly
builder.Services.AddElasticsearchIndexes(typeof(IContactManagementApiMarker));

// Use the shared Kafka indexer; get topic from config
builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaOutboxEventsHandler>(
        sp, "contact-events"));

var app = builder.Build();

await app.EnsureElasticsearchIndexesAsync();

app.MapDefaultEndpoints();
app.MapEndpoints();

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
