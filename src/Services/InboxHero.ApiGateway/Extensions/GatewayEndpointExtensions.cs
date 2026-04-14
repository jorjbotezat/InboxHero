namespace InboxHero.ApiGateway.Extensions;

public static class GatewayEndpointExtensions
{
    public static WebApplication MapGatewayEndpoints(this WebApplication app)
    {

        if (app.Environment.IsDevelopment())
        {
            app.MapHealthChecks("/health").AllowAnonymous();

            app.MapHealthChecks("/alive", new HealthCheckOptions
            {
                Predicate = r => r.Tags.Contains("live")
            }).AllowAnonymous();
        }

        return app;
    }
}
