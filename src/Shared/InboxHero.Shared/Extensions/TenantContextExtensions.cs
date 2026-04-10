using InboxHero.Shared.TenantContext;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InboxHero.Shared.Extensions;

/// <summary>
/// Extension methods for configuring tenant context services
/// </summary>
public static class TenantContextExtensions
{
    /// <summary>
    /// Adds tenant context services to the service collection.
    /// Safe to call multiple times - uses TryAddScoped to prevent duplicate registrations.
    /// </summary>
    public static IServiceCollection AddTenantContext(this IServiceCollection services)
    {
        services.TryAddScoped<CurrentTenantContext>();
        services.TryAddScoped<ITenantContext>(sp => sp.GetRequiredService<CurrentTenantContext>());

        return services;
    }

    /// <summary>
    /// Adds the tenant middleware to the application pipeline
    /// </summary>
    public static IApplicationBuilder UseTenantContext(this IApplicationBuilder app)
    {
        app.UseMiddleware<TenantMiddleware>();
        return app;
    }
}
