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
}

if (await app.ApplyMigrationsAsync<TemplateCatalogDbContext>(args))
{
    return;
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

await app.RunAsync();
