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
builder.AddAzureBlobServiceClient(ResourceNames.TemplateStorage);
builder.Services.AddScoped<ITemplateStorageService, AzureBlobTemplateStorage>();
builder.Services.AddScoped<IImageStorageService, AzureBlobImageStorage>();

builder.Services.AddOptions<ThumbnailGenerationOptions>()
    .BindConfiguration(ThumbnailGenerationOptions.SectionName);
builder.Services.AddScoped<ITemplateThumbnailGenerator, PlaywrightTemplateThumbnailGenerator>();
builder.Services.AddSingleton<ITemplateThumbnailQueue, TemplateThumbnailQueue>();
builder.Services.AddHostedService<TemplateThumbnailWorker>();

builder.Services.AddEndpoints(typeof(IEmailTemplateServiceApiMarker));
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(IEmailTemplateServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka, settings =>
{
    settings.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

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
}

if (await app.ApplyMigrationsAsync<EmailTemplateDbContext>(args))
{
    return;
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

await app.RunAsync();
