using InboxHero.ApiGateway.Extensions;
using InboxHero.ApiGateway.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Add memory cache for OpenAPI aggregation
builder.Services.AddMemoryCache();

// Add HttpClient for fetching OpenAPI documents
builder.Services.AddHttpClient();

// Add OpenAPI aggregator
builder.Services.AddSingleton<OpenApiAggregator>();

// Add YARP Reverse Proxy with service discovery
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver();

var app = builder.Build();

// Map gateway endpoints (without tenant middleware)
app.MapGatewayEndpoints();

// Map development endpoints
if (app.Environment.IsDevelopment())
{
    app.MapOpenApiEndpoints();
    app.MapDiagnosticEndpoints();
    app.MapScalarDocumentation();
}

// Map YARP routes
app.MapReverseProxy();

app.Run();
