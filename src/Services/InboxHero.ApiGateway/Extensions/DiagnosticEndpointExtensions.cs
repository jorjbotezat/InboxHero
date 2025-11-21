namespace InboxHero.ApiGateway.Extensions;

public static class DiagnosticEndpointExtensions
{
    public static WebApplication MapDiagnosticEndpoints(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            return app;
        }

        app.MapGet("/openapi/services", (IProxyConfigProvider proxyConfig) =>
        {
            var config = proxyConfig.GetConfig();
            var services = config.Routes
                .Where(r => r.RouteId.EndsWith("-route", StringComparison.OrdinalIgnoreCase))
                .Select(r => new
                {
                    r.RouteId,
                    r.ClusterId,
                    r.Match.Path,
                    Cluster = config.Clusters.FirstOrDefault(c => c.ClusterId == r.ClusterId)
                })
                .ToList();

            return Results.Ok(services);
        })
        .ExcludeFromDescription()
        .WithName("GetDiscoveredServices")
        .WithTags("Diagnostics")
        .WithSummary("View discovered YARP services and routes")
        .WithDescription("Shows all discovered services from YARP configuration for debugging");

        return app;
    }
}
