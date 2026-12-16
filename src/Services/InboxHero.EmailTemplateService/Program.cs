var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// CORS policy for public image serving — Unlayer editor iframe (unlayer.com) fetches
// images cross-origin when rendering the email preview.
var configuredOrigins = (builder.Configuration["Cors:AllowedOrigins"] ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

string[] defaultOrigins = builder.Environment.IsDevelopment()
    ? ["https://editor.unlayer.com", "https://unlayer.com", "http://localhost:4200", "https://localhost:4200"]
    : ["https://editor.unlayer.com", "https://unlayer.com"];

string[] allowedOrigins = [.. configuredOrigins, .. defaultOrigins];

builder.Services.AddCors(options =>
{
    options.AddPolicy("PublicImages", policy =>
        policy.WithOrigins(allowedOrigins)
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
builder.Services.AddScoped<ITemplateThumbnailGenerator, PlaywrightTemplateThumbnailGenerator>();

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
    b.Config.EnableAutoCommit = false;
    b.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka, settings =>
{
    settings.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

builder.Services.AddSingleton(_ =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<EmailTemplateContentUpdatedDomainEvent>();
    return resolver;
});

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

builder.Services.AddKafkaEventsHandler(TopicNames.TemplateEvents);

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<SqlOutboxProcessor<EmailTemplateDbContext>>(
        sp, TopicNames.TemplateEvents));

builder.Services.AddHostedService<SqlOutboxCleaner<EmailTemplateDbContext>>();

builder.Services.AddOpenApi();
builder.Services.AddGrpc();

var app = builder.Build();

app.UseAuthentication();
app.UseTenantContext();
app.UseAuthorization();

app.MapDefaultEndpoints();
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

await app.RunAsync();
