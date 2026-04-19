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
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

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

    // Development-only seed: insert the default Tenant and TenantMembership if they don't already exist
    var seedId = new Guid("a0000000-0000-0000-0000-000000000001");
    var seedTenantId = new Guid("08fa3a83-ceec-411c-90f8-fff7b98f27af");
    const string seedUserId = "22efff06-41c5-4e7a-9351-cfa56595eb51";

    // 1. Seed the Tenant record
    var tenantExists = await dbContext.Tenants.AnyAsync(t => t.Id == seedTenantId);
    if (!tenantExists)
    {
        var seedTenant = Tenant.Create(seedTenantId, "Demo Tenant");
        dbContext.Tenants.Add(seedTenant);
        await dbContext.SaveChangesAsync();
        logger.LogInformation("Dev seed: inserted Tenant 'Demo Tenant' ({TenantId}).", seedTenantId);
    }
    else
    {
        logger.LogInformation("Dev seed: Tenant already exists, skipping.");
    }

    // 2. Seed the TenantMembership record
    var alreadySeeded = await dbContext.TenantMemberships.AnyAsync(m =>
        m.Id == seedId || (m.TenantId == seedTenantId && m.UserId == seedUserId));

    if (!alreadySeeded)
    {
        var seedMembership = TenantMembership.CreateWithId(
            id: seedId,
            tenantId: seedTenantId,
            userId: seedUserId,
            userEmail: "owner@inboxhero.local",
            roles: ["TenantOwner"]);
        dbContext.TenantMemberships.Add(seedMembership);
        await dbContext.SaveChangesAsync();
        logger.LogInformation("Dev seed: inserted default TenantMembership for {Email}.", seedMembership.UserEmail);
    }
    else
    {
        logger.LogInformation("Dev seed: TenantMembership already exists, skipping.");
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.Run();
