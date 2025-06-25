namespace InboxHero.Shared.Endpoints;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

public static class RegisterEndpointExtensions
{
    public static void AddEndpoints(this IServiceCollection services, Type type)
    {
        services.Scan(scan =>
            scan.FromAssembliesOf(type)
                .AddClasses(classes =>
                    classes
                        .AssignableTo<IEndpoint>()
                        .Where(typeInfo => typeInfo is { IsAbstract: false, IsInterface: false })
                )
                .AsImplementedInterfaces()
                .WithTransientLifetime()
        );
    }

    public static void MapEndpoints(
        this WebApplication app)
    {
        using var scope = app.Services.CreateScope();

        var endpoints = scope.ServiceProvider.GetRequiredService<IEnumerable<IEndpoint>>();

        var builder = app.MapGroup("/api/v{version:apiVersion}");

        if (app.Environment.IsDevelopment())
        {
            builder.DisableAntiforgery();
        }

        foreach (var endpoint in endpoints)
        {
            endpoint.MapEndpoint(builder);
        }
    }
}
