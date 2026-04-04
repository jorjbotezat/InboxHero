using InboxHero.EmailTemplateService.Infrastructure.Storage;
using InboxHero.EmailTemplateService.Serialization;
using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Serialization;
using InboxHero.Shared.Outbox;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// CORS policy for public image serving — Unlayer editor iframe (unlayer.com) fetches
// images cross-origin when rendering the email preview.
builder.Services.AddCors(options =>
{
    options.AddPolicy("PublicImages", policy =>
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader());
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Add(EmailTemplateServiceJsonContext.Default);
    options.SerializerOptions.TypeInfoResolverChain.Add(SharedContractsJsonContext.Default);
});

builder.Services.AddSingleton<PublishDomainEventInterceptor>();

// SQL Server DbContext
builder.Services.AddDbContextPool<EmailTemplateDbContext>((sp, options) =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString(ResourceNames.EmailTemplateDb)!);
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

// Azure Blob Storage
builder.Services.AddSingleton(x =>
    new BlobServiceClient(builder.Configuration.GetConnectionString(ResourceNames.TemplateStorage)));
builder.Services.AddScoped<ITemplateStorageService, AzureBlobTemplateStorage>();
builder.Services.AddScoped<IImageStorageService, AzureBlobImageStorage>();

builder.Services.AddEndpoints(typeof(IEmailTemplateServiceApiMarker));
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(IEmailTemplateServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

// Kafka Consumer for outbox pattern
builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, b =>
{
    b.Config.GroupId = "template-events-consumer";
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka);

builder.Services.AddSingleton(_ =>
{
    var resolver = new OutboxEventTypeResolver();
    return resolver;
});

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration);

builder.Services.AddKafkaEventsHandler(TopicNames.TemplateEvents);

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<SqlOutboxProcessor<EmailTemplateDbContext>>(
        sp, TopicNames.TemplateEvents));

builder.Services.AddHostedService<SqlOutboxCleaner<EmailTemplateDbContext>>();

builder.Services.AddOpenApi();
builder.Services.AddGrpc();

var app = builder.Build();

app.MapDefaultEndpoints();

app.UseAuthentication();
app.UseAuthorization();
app.UseTenantContext();

app.UseCors();
app.MapEndpoints();
app.MapGrpcService<GetHtmlEmailTemplateRpcService>();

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
