using InboxHero.ApiGateway.OpenApi;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;

namespace InboxHero.ApiGateway.Extensions;

/// <summary>
/// Extension methods for mapping OpenAPI-related endpoints
/// </summary>
public static class OpenApiEndpointExtensions
{
    /// <summary>
    /// Maps OpenAPI aggregation and debug endpoints for development
    /// </summary>
    public static WebApplication MapOpenApiEndpoints(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            return app;
        }

        // Aggregated OpenAPI document endpoint
        app.MapGet("/openapi/v1.json", async (OpenApiAggregator aggregator, HttpContext context) =>
        {
            var baseUrl = $"{context.Request.Scheme}://{context.Request.Host}";
            var aggregatedDoc = await aggregator.AggregateOpenApiDocumentsAsync(baseUrl);
            return Results.Content(aggregatedDoc.RootElement.ToString(), "application/json");
        })
        .ExcludeFromDescription()
        .WithName("GetAggregatedOpenApi")
        .WithTags("OpenAPI");

        // Cache refresh endpoint
        app.MapPost("/openapi/refresh", (IMemoryCache cache) =>
        {
            cache.Remove("aggregated-openapi");
            return Results.Ok(new { message = "OpenAPI cache cleared. Next request will fetch fresh data." });
        })
        .ExcludeFromDescription()
        .WithName("RefreshOpenApiCache")
        .WithTags("OpenAPI");

        return app;
    }
}
