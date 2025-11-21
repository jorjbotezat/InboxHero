using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace InboxHero.ApiGateway.Extensions;

public static class GatewayEndpointExtensions
{
    public static WebApplication MapGatewayEndpoints(this WebApplication app)
    {

        if (app.Environment.IsDevelopment())
        {
            app.MapHealthChecks("/health");

            app.MapHealthChecks("/alive", new HealthCheckOptions
            {
                Predicate = r => r.Tags.Contains("live")
            });
        }

        app.UseExceptionHandler();

        return app;
    }
}
