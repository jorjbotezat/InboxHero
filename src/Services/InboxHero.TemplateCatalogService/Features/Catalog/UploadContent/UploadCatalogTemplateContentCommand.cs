namespace InboxHero.TemplateCatalogService.Features.Catalog.UploadContent;

public sealed record UploadCatalogTemplateContentCommand(
    Guid TemplateId,
    string Html,
    string? DesignJson = null) : IRequest;

internal sealed class UploadCatalogTemplateContentCommandHandler(
    TemplateCatalogDbContext dbContext,
    ICatalogStorageService storageService)
    : IRequestHandler<UploadCatalogTemplateContentCommand>
{
    public async Task Handle(UploadCatalogTemplateContentCommand request, CancellationToken cancellationToken)
    {
        var template = await dbContext.CatalogTemplates
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken);

        if (template is null)
        {
            throw new NotFoundException($"Catalog template with ID {request.TemplateId} was not found.");
        }

        await storageService.SaveHtmlAsync(template.Id, request.Html, cancellationToken);

        if (!string.IsNullOrWhiteSpace(request.DesignJson))
        {
            await storageService.SaveDesignJsonAsync(template.Id, request.DesignJson, cancellationToken);
        }

        template.MarkContentUpdated();
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
