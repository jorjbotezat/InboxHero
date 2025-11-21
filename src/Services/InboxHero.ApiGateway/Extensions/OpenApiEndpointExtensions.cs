using InboxHero.ApiGateway.OpenApi;

namespace InboxHero.ApiGateway.Extensions;

public static class OpenApiEndpointExtensions
{
    public static WebApplication MapOpenApiEndpoints(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            return app;
        }

        app.MapGet("/openapi/v1.json", async (OpenApiAggregator aggregator, HttpContext context) =>
        {
            var baseUrl = $"{context.Request.Scheme}://{context.Request.Host}";
            var aggregatedDoc = await aggregator.AggregateOpenApiDocumentsAsync(baseUrl);
            return Results.Content(aggregatedDoc.RootElement.ToString(), "application/json");
        })
        .ExcludeFromDescription()
        .WithName("GetAggregatedOpenApi")
        .WithTags("OpenAPI");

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
