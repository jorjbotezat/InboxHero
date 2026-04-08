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

// Add JWT authentication and authorization
builder.Services.AddInboxHeroAuth(builder.Configuration);

var app = builder.Build();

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

// Exception handler must come before auth middleware so exceptions during
// authentication/authorization are caught and returned as proper error responses.
app.UseExceptionHandler();

// Enable CORS
app.UseCors();

// Add authentication and authorization before YARP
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
