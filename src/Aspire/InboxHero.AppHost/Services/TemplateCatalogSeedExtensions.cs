namespace InboxHero.AppHost.Services;

public static class TemplateCatalogSeedExtensions
{
    public static IResourceBuilder<TResource> AddTemplateCatalogSeedCommand<TResource>(
        this IResourceBuilder<TResource> templateCatalogResource)
        where TResource : IResourceWithEndpoints
    {
        templateCatalogResource.WithHttpCommand(
            path: "/api/catalog/seed",
            displayName: "Populate Template Catalog",
            commandOptions: new HttpCommandOptions
            {
                Description = "Seeds curated Unlayer email templates (HTML + JSON) from the repository into Azure Blob Storage and PostgreSQL.",
                Method = HttpMethod.Post,
                IconName = "DatabaseArrowUp",
                IconVariant = IconVariant.Filled,
                IsHighlighted = true,
                ConfirmationMessage = "Populate the Email Template Catalog with starter Unlayer templates from the repository?"
            });

        return templateCatalogResource;
    }
}
