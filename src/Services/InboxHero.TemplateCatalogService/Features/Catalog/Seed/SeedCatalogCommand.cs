using Microsoft.Extensions.Hosting;

namespace InboxHero.TemplateCatalogService.Features.Catalog.Seed;

public sealed record SeedCatalogCommand : IRequest<SeedCatalogResponse>;

public sealed class SeedCatalogCommandHandler(
    TemplateCatalogDbContext dbContext,
    ICatalogStorageService storageService,
    IHostEnvironment hostEnvironment) : IRequestHandler<SeedCatalogCommand, SeedCatalogResponse>
{
    public async Task<SeedCatalogResponse> Handle(SeedCatalogCommand request, CancellationToken cancellationToken)
    {
        var seedDir = Path.Combine(AppContext.BaseDirectory, "SeedData", "Templates");
        if (!Directory.Exists(seedDir))
        {
            // Fallback for tests or local execution where content root may differ
            var contentRoot = hostEnvironment.ContentRootPath;
            seedDir = Path.Combine(contentRoot, "SeedData", "Templates");
        }

        if (!Directory.Exists(seedDir))
        {
            throw new DirectoryNotFoundException($"Template seed directory not found at: {seedDir}");
        }

        var templateDirs = Directory.GetDirectories(seedDir);
        var seededSlugs = new List<string>();

        foreach (var dir in templateDirs)
        {
            var metadataPath = Path.Combine(dir, "metadata.json");
            var htmlPath = Path.Combine(dir, "template.html");
            var designJsonPath = Path.Combine(dir, "design.json");

            if (!File.Exists(metadataPath) || !File.Exists(htmlPath) || !File.Exists(designJsonPath))
            {
                continue;
            }

            var metadataJson = await File.ReadAllTextAsync(metadataPath, cancellationToken);
            var metadata = JsonSerializer.Deserialize(metadataJson, TemplateCatalogServiceJsonContext.Default.TemplateSeedMetadata)
                ?? throw new InvalidOperationException($"Failed to deserialize seed metadata at: {metadataPath}");

            var htmlContent = await File.ReadAllTextAsync(htmlPath, cancellationToken);
            var designJsonContent = await File.ReadAllTextAsync(designJsonPath, cancellationToken);

            var normalizedSlug = CatalogTemplate.NormalizeSlug(metadata.Slug);

            var existingTemplate = await dbContext.CatalogTemplates
                .FirstOrDefaultAsync(t => t.Slug == normalizedSlug || (metadata.Id.HasValue && t.Id == metadata.Id.Value), cancellationToken);

            Guid templateId;
            if (existingTemplate is not null)
            {
                templateId = existingTemplate.Id;
                existingTemplate.UpdateMetadata(metadata.Name, metadata.Category, metadata.Subject, metadata.Description);
                existingTemplate.MarkContentUpdated();
            }
            else
            {
                templateId = metadata.Id ?? Guid.CreateVersion7();
                var newTemplate = CatalogTemplate.Create(
                    metadata.Slug,
                    metadata.Name,
                    metadata.Category,
                    metadata.Subject,
                    metadata.Description,
                    templateId);

                newTemplate.MarkContentUpdated();
                dbContext.CatalogTemplates.Add(newTemplate);
            }

            await storageService.SaveHtmlAsync(templateId, htmlContent, cancellationToken);
            await storageService.SaveDesignJsonAsync(templateId, designJsonContent, cancellationToken);

            seededSlugs.Add(normalizedSlug);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return new SeedCatalogResponse(seededSlugs.Count, seededSlugs);
    }
}
