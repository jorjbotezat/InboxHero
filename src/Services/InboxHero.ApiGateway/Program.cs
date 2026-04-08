var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddMemoryCache();

builder.Services.AddHttpClient();

builder.Services.AddSingleton<OpenApiAggregator>();

// Add CORS for Angular development
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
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
builder.Services.AddInboxHeroAuth(builder.Configuration);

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

// RequireAuthorization() ensures JWT validation runs for all proxied requests.
// Without it, YARP would forward anonymous requests upstream without any auth check.
app.MapReverseProxy().RequireAuthorization();

app.Run();
