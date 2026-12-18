var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddKeyedAzureBlobServiceClient(ResourceNames.ExportStorage);

builder.Services.AddInboxHeroExportGateway(builder.Configuration);
builder.Services.AddMemoryCache();

builder.Services.AddHttpClient();

builder.Services.AddSingleton<OpenApiAggregator>();

// Add CORS using browser-facing origins injected by Aspire (BrowserOrigins)
var allowedOrigins = (builder.Configuration["Cors:AllowedOrigins"] ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

if (allowedOrigins.Length == 0 && builder.Environment.IsDevelopment())
{
    allowedOrigins = ["http://localhost:4200", "https://localhost:4200"];
}

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        }
    });

    // Public image assets fetched cross-origin by configured origins
    options.AddPolicy("PublicImages", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        }
    });
});

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver();

// Add InboxHero JWT Bearer authentication
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

// Add IP-partitioned rate limiting for public gateway endpoints
builder.Services.AddGatewayRateLimiting();

var app = builder.Build();

// Exception handler must be first
app.UseExceptionHandler();

// Handle Chrome's Private Network Access preflight.
// Public sites (e.g. editor.unlayer.com) fetching localhost resources must
// receive Access-Control-Allow-Private-Network: true or Chrome blocks the request.
app.Use(async (context, next) =>
{
    if (context.Request.Method == HttpMethods.Options &&
        context.Request.Headers.ContainsKey("Access-Control-Request-Private-Network"))
    {
        context.Response.Headers.Append("Access-Control-Allow-Private-Network", "true");
    }
    await next();
});

// Enable CORS
app.UseCors();

// JWT Bearer validation, authorization, and rate limiting
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGatewayEndpoints();
app.MapExportDownloadEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApiEndpoints();
    app.MapDiagnosticEndpoints();
    app.MapScalarDocumentation();
}

// Route-level authorization is configured in ReverseProxy:Routes.AuthorizationPolicy.
// This keeps most proxied APIs protected while allowing explicitly public routes
// such as /api/images used by the email editor and rendered email content.
app.MapReverseProxy();

await app.RunAsync();
