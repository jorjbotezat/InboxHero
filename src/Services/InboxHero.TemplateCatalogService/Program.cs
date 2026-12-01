var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Add(TemplateCatalogServiceJsonContext.Default);
});

// PostgreSQL DbContext
builder.Services.AddDbContextPool<TemplateCatalogDbContext>(options =>
{
    options.UseNpgsql(builder.Configuration.GetConnectionString(ResourceNames.TemplateCatalogDb)!);
});

// Azure Blob Storage
builder.Services.AddSingleton(x =>
    new BlobServiceClient(builder.Configuration.GetConnectionString(ResourceNames.TemplateStorage)));
builder.Services.AddScoped<ICatalogStorageService, AzureBlobCatalogStorage>();

builder.Services.AddEndpoints(typeof(ITemplateCatalogServiceApiMarker));
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(ITemplateCatalogServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

// Authentication & Authorization (Global resource - NO UseTenantContext)
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

builder.Services.AddOpenApi();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapDefaultEndpoints();
app.MapEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<TemplateCatalogDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    logger.LogInformation("Ensuring PostgreSQL database and running migrations for TemplateCatalogService...");
    try
    {
        await dbContext.Database.MigrateAsync();
        logger.LogInformation("TemplateCatalogService PostgreSQL migrations completed successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error running database migrations for TemplateCatalogService.");
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

await app.RunAsync();
