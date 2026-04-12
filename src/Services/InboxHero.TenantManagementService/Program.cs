var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Configure Keycloak Admin Options with validation
builder.Services
    .AddOptions<KeycloakAdminOptions>()
    .BindConfiguration(KeycloakAdminOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services
    .AddOptions<TenantManagementOptions>()
    .BindConfiguration(TenantManagementOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

// Plain HTTP client for token endpoint (no auth required)
builder.Services.AddHttpClient("keycloak-token");

// Register Keycloak Admin Token Cache (singleton)
builder.Services.AddSingleton<KeycloakAdminTokenCache>();

// Register Keycloak Admin Token Handler (transient — used by HttpClientFactory)
builder.Services.AddTransient<KeycloakAdminTokenHandler>();

// Configure Keycloak Admin HTTP Client with token injection
builder.Services.AddHttpClient("keycloak-admin", (sp, client) =>
{
    var options = sp.GetRequiredService<IOptions<KeycloakAdminOptions>>().Value;
    client.BaseAddress = new Uri(options.AuthServerUrl);
})
.AddHttpMessageHandler<KeycloakAdminTokenHandler>();

// SQL Server DbContext
builder.Services.AddDbContextPool<TenantManagementDbContext>((sp, options) =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString(ResourceNames.TenantManagementDb)!);
});

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration);
builder.Services.AddTenantContext();

// MediatR
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(ITenantManagementServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

// Endpoints discovery with Scrutor
builder.Services.AddEndpoints(typeof(ITenantManagementServiceApiMarker));

builder.Services.AddOpenApi();

var app = builder.Build();

app.UseAuthentication();
app.UseTenantContext();
app.UseAuthorization();

app.MapDefaultEndpoints();

// Map discovered endpoints
app.MapEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<TenantManagementDbContext>();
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
