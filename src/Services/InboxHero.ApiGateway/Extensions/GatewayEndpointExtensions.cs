using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace InboxHero.ApiGateway.Extensions;

/// <summary>
/// Extension methods for API Gateway application configuration
/// </summary>
public static class GatewayEndpointExtensions
{
    /// <summary>
    /// Maps gateway endpoints without tenant middleware
    /// The gateway forwards requests to backend services where tenant validation occurs
    /// </summary>
    public static WebApplication MapGatewayEndpoints(this WebApplication app)
    {
        // NOTE: Tenant middleware is NOT applied here
        // The gateway is a pass-through proxy - tenant validation happens in backend services
        
        // Health checks
        if (app.Environment.IsDevelopment())
        {
            // All health checks must pass for app to be considered ready to accept traffic after starting
            app.MapHealthChecks("/health");

            // Only health checks tagged with the "live" tag must pass for app to be considered alive
            app.MapHealthChecks("/alive", new HealthCheckOptions
            {
                Predicate = r => r.Tags.Contains("live")
            });
        }

        // Exception handling
        app.UseExceptionHandler();

        return app;
    }
}
