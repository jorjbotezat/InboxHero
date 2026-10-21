namespace InboxHero.TemplateCatalogService.Features.Catalog.Create;

public sealed record CreateCatalogTemplateCommand(
    string Slug,
    string Name,
    string Category,
    string? Subject = null,
    string? Description = null) : IRequest<CatalogTemplateResponse>;

internal sealed class CreateCatalogTemplateCommandHandler(TemplateCatalogDbContext dbContext)
    : IRequestHandler<CreateCatalogTemplateCommand, CatalogTemplateResponse>
{
    public async Task<CatalogTemplateResponse> Handle(CreateCatalogTemplateCommand request, CancellationToken cancellationToken)
    {
        var normalizedSlug = CatalogTemplate.NormalizeSlug(request.Slug);

        var slugExists = await dbContext.CatalogTemplates
            .AnyAsync(t => t.Slug == normalizedSlug, cancellationToken);

        if (slugExists)
        {
            throw new ConflictException($"A catalog template with slug '{normalizedSlug}' already exists.");
        }

        var template = CatalogTemplate.Create(
            normalizedSlug,
            request.Name,
            request.Category,
            request.Subject,
            request.Description);

        dbContext.CatalogTemplates.Add(template);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new CatalogTemplateResponse(template);
    }
}
