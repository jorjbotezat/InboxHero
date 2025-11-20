using Microsoft.AspNetCore.Builder;
using Scalar.AspNetCore;

namespace InboxHero.ApiGateway.Extensions;

/// <summary>
/// Extension methods for configuring Scalar API documentation UI
/// </summary>
public static class ScalarEndpointExtensions
{
    /// <summary>
    /// Maps Scalar API reference documentation UI
    /// </summary>
    public static WebApplication MapScalarDocumentation(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            return app;
        }

        app.MapScalarApiReference(options =>
        {
            options
                .WithTitle("InboxHero API Gateway")
                .WithTheme(ScalarTheme.Purple)
                .WithDefaultHttpClient(ScalarTarget.CSharp, ScalarClient.HttpClient)
                .AddPreferredSecuritySchemes("http");
        });

        return app;
    }
}
