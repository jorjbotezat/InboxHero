var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddMemoryCache();

builder.Services.AddHttpClient();

builder.Services.AddSingleton<OpenApiAggregator>();

// Add CORS using browser-facing origins injected by Aspire (BrowserOrigins)
var allowedOrigins = (builder.Configuration["Cors:AllowedOrigins"] ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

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
        else if (builder.Environment.IsDevelopment())
        {
            policy.WithOrigins("http://localhost:4200")
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        }
    });

    // Public image assets fetched cross-origin by editor.unlayer.com and rendered emails
    options.AddPolicy("PublicImages", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver();

// Add InboxHero JWT Bearer authentication
builder.Services.AddInboxHeroAuth(builder.Configuration, builder.Environment);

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

// JWT Bearer validation and authorization
app.UseAuthentication();
app.UseAuthorization();

app.MapGatewayEndpoints();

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
