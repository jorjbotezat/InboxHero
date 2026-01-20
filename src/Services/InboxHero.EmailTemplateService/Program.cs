using InboxHero.EmailTemplateService.Infrastructure.Storage;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddSingleton<PublishDomainEventInterceptor>();

// SQL Server DbContext
builder.Services.AddDbContextPool<EmailTemplateDbContext>((sp, options) =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("inboxHero-EmailTemplatesdb")!);
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

// Azure Blob Storage
builder.Services.AddSingleton(x =>
    new BlobServiceClient(builder.Configuration.GetConnectionString("inboxHero-template-storage")));
builder.Services.AddScoped<ITemplateStorageService, AzureBlobTemplateStorage>();

builder.Services.AddEndpoints(typeof(IEmailTemplateServiceApiMarker));
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(IEmailTemplateServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

// Kafka Consumer for outbox pattern
builder.AddKafkaConsumer<string, string>("kafka", b =>
{
    b.Config.GroupId = "template-events-consumer";
});

builder.Services.AddSingleton(_ => new OutboxEventTypeResolver());

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaEventsHandler>(
        sp, "template-events"));

builder.Services.AddOpenApi();

var app = builder.Build();

app.MapDefaultEndpoints();
app.MapEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<EmailTemplateDbContext>();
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
