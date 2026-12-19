namespace InboxHero.EmailTemplateService.Features.Templates.UploadContent;

public sealed record UploadTemplateContentCommand(
    Guid TenantId,
    Guid TemplateId,
    string Html,
    string? DesignJson
) : IRequest;

internal sealed class UploadTemplateContentHandler(
    EmailTemplateDbContext dbContext,
    ITemplateStorageService storageService,
    ITemplateThumbnailQueue thumbnailQueue,
    ILogger<UploadTemplateContentHandler> logger) : IRequestHandler<UploadTemplateContentCommand>
{
    public async Task Handle(UploadTemplateContentCommand request, CancellationToken cancellationToken)
    {
        var template = await dbContext.EmailTemplates
            .FirstOrDefaultAsync(
                t => t.Id == request.TemplateId && t.TenantId == request.TenantId,
                cancellationToken) ?? throw new NotFoundException($"Template with ID {request.TemplateId} not found");

        await storageService.SaveHtmlAsync(template.TenantId, template.Id, request.Html, cancellationToken);
        await UpdateDesignJsonAsync(template, request.DesignJson, cancellationToken);

        template.MarkContentUpdated();
        await dbContext.SaveChangesAsync(cancellationToken);

        thumbnailQueue.TryEnqueue(template.TenantId, template.Id);

        logger.LogInformation(
            "Uploaded template content. TenantId={TenantId}, TemplateId={TemplateId}",
            template.TenantId,
            template.Id);
    }

    private async Task UpdateDesignJsonAsync(
        EmailTemplate template,
        string? designJson,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(designJson))
        {
            await storageService.SaveDesignJsonAsync(template.TenantId, template.Id, designJson, cancellationToken);
            template.EnableVisualTemplate();
            return;
        }

        if (template.DesignJsonBlobPath is not null)
        {
            await storageService.DeleteDesignJsonAsync(template.TenantId, template.Id, cancellationToken);
            template.MarkAsHtmlOnlyTemplate();
        }
    }
}
