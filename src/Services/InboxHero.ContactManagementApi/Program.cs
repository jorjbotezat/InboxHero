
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

builder.Services.AddExceptionHandler<NotFoundExceptionHandler>();
builder.Services.AddProblemDetails();


// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddEndpoints(typeof(IContactManagementApiMarker));
builder.Services.AddMediatR(config => config.RegisterServicesFromAssembly(typeof(IContactManagementApiMarker).Assembly));
builder.Services.AddScoped<IContactRepository, ContactRepository>();
builder.AddKafkaConsumer<string, string>("kafka", builder =>
{
    builder.Config.GroupId = "contact-events-indexer";
});

builder.AddElasticsearchClient("elasticsearch");

// Run the Kafka -> Elasticsearch indexer
builder.Services.AddHostedService<KafkaContactEventsIndexer>();

var app = builder.Build();

app.MapDefaultEndpoints();

app.MapEndpoints();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<ContactManagementDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>(); // Get a logger for startup messages

    logger.LogInformation("Ensuring Cosmos DB database and 'Contacts' container are created...");
    try
    {
        // This will create the "MyCosmosDb" database if it doesn't exist.
        // It will then create the "Contacts" container within that database
        // if it doesn't exist, using the partition key and unique key policies
        // defined in your AppDbContext's OnModelCreating.
        await dbContext.Database.EnsureCreatedAsync();
        logger.LogInformation("Cosmos DB database and 'Contacts' container ensured successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while ensuring Cosmos DB database and 'Contacts' container creation. Application might not function correctly.");
        // Depending on your application's robustness, you might choose to re-throw the exception
        // to prevent the app from starting if the database is critical for operation.
        // throw;
    }
}

app.UseHttpsRedirection();


app.Run();

