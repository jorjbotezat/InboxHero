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

public sealed record SeedCatalogResponse(
    int SeededCount,
    IReadOnlyList<string> Slugs);

public sealed record TemplateSeedMetadata(
    Guid? Id,
    string Slug,
    string Name,
    string Category,
    string? Subject,
    string? Description);
