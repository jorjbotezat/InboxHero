using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace InboxHero.TemplateCatalogService.Features.Catalog.Seed;

public sealed class SeedCatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var env = app.ServiceProvider.GetRequiredService<IHostEnvironment>();

        var route = app.MapPost(
            "/catalog/seed",
            async (ISender sender, CancellationToken cancellationToken) =>
            {
                var response = await sender.Send(new SeedCatalogCommand(), cancellationToken);
                return TypedResults.Ok(response);
            });

        if (env.IsDevelopment())
        {
            route.AllowAnonymous();
        }
        else
        {
            route.RequireAuthorization(InboxHeroPolicies.RequiresPlatformAdmin);
        }

        route
            .Produces<SeedCatalogResponse>(StatusCodes.Status200OK)
            .WithTags("Catalog")
            .WithName(nameof(SeedCatalogEndpoint))
            .WithSummary("Populate template catalog")
            .WithDescription("Seeds curated Unlayer email templates (HTML + JSON) into Blob Storage and PostgreSQL.");
    }
}
