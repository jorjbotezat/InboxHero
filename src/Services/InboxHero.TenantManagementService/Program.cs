using InboxHero.TenantManagementService.Features.Invitations.Services;
using InboxHero.TenantManagementService.Infrastructure.Keycloak;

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
builder.Services.AddScoped<IInvitationLookup, InvitationLookup>();
builder.Services.AddScoped<IKeycloakService, KeycloakService>();

// Configure Keycloak Admin HTTP Client with token injection
builder.Services.AddHttpClient("keycloak-admin", (sp, client) =>
{
    var options = sp.GetRequiredService<IOptions<KeycloakAdminOptions>>().Value;
    client.BaseAddress = new Uri(options.AuthServerUrl);
})
.AddHttpMessageHandler<KeycloakAdminTokenHandler>();

builder.Services.AddSingleton<PublishDomainEventInterceptor>();

// SQL Server DbContext
builder.Services.AddDbContextPool<TenantManagementDbContext>((sp, options) =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString(ResourceNames.TenantManagementDb)!);
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

// MediatR
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(ITenantManagementServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka);

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<SqlOutboxProcessor<TenantManagementDbContext>>(
        sp, TopicNames.TenantEvents));

builder.Services.AddHostedService<SqlOutboxCleaner<TenantManagementDbContext>>();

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
}

await TenantManagementSeeder.SeedAsync(app.Services, app.Environment);

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.Run();
