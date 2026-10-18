namespace InboxHero.TemplateCatalogService.Features.Catalog.Delete;

public sealed record DeleteCatalogTemplateCommand(Guid TemplateId) : IRequest;

internal sealed class DeleteCatalogTemplateCommandHandler(
    TemplateCatalogDbContext dbContext,
    ICatalogStorageService storageService)
    : IRequestHandler<DeleteCatalogTemplateCommand>
{
    public async Task Handle(DeleteCatalogTemplateCommand request, CancellationToken cancellationToken)
    {
        var template = await dbContext.CatalogTemplates
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken);

        if (template is null)
        {
            throw new NotFoundException($"Catalog template with ID {request.TemplateId} was not found.");
        }

        await storageService.DeleteTemplateFilesAsync(template.Id, cancellationToken);
        dbContext.CatalogTemplates.Remove(template);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
