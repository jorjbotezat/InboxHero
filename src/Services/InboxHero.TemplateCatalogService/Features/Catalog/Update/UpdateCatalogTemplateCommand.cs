namespace InboxHero.TemplateCatalogService.Features.Catalog.Update;

public sealed record UpdateCatalogTemplateCommand(
    Guid TemplateId,
    string Name,
    string Category,
    string? Subject = null,
    string? Description = null) : IRequest<CatalogTemplateResponse>;

internal sealed class UpdateCatalogTemplateCommandHandler(TemplateCatalogDbContext dbContext)
    : IRequestHandler<UpdateCatalogTemplateCommand, CatalogTemplateResponse>
{
    public async Task<CatalogTemplateResponse> Handle(UpdateCatalogTemplateCommand request, CancellationToken cancellationToken)
    {
        var template = await dbContext.CatalogTemplates
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken);

        if (template is null)
        {
            throw new NotFoundException($"Catalog template with ID {request.TemplateId} was not found.");
        }

        template.UpdateMetadata(request.Name, request.Category, request.Subject, request.Description);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new CatalogTemplateResponse(template);
    }
}
