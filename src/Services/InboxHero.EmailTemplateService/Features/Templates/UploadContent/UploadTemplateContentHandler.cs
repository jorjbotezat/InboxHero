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
    ILogger<UploadTemplateContentHandler> logger) : IRequestHandler<UploadTemplateContentCommand>
{
    public async Task Handle(UploadTemplateContentCommand request, CancellationToken cancellationToken)
    {
        // 1. Get template from database
        var template = await dbContext.EmailTemplates
            .FirstOrDefaultAsync(
                t => t.Id == request.TemplateId && t.TenantId == request.TenantId,
                cancellationToken);

        if (template is null)
        {
            throw new NotFoundException($"Template with ID {request.TemplateId} not found");
        }

        try
        {
            // 2. Upload HTML to blob storage
            await storageService.SaveHtmlAsync(
                template.TenantId,
                template.Id,
                request.Html,
                cancellationToken);

            // 3. Handle design JSON
            if (!string.IsNullOrWhiteSpace(request.DesignJson))
            {
                // Upload design JSON
                await storageService.SaveDesignJsonAsync(
                    template.TenantId,
                    template.Id,
                    request.DesignJson,
                    cancellationToken);

                // Ensure template is marked as a visual template
                template.EnableVisualTemplate();
            }
            else if (template.DesignJsonBlobPath is not null)
            {
                // User cleared design content, delete blob
                await storageService.DeleteDesignJsonAsync(
                    template.TenantId,
                    template.Id,
                    cancellationToken);

                template.MarkAsHtmlOnlyTemplate();
            }

            // 4. Update LastModifiedAt
            template.MarkContentUpdated();
            await dbContext.SaveChangesAsync(cancellationToken);

            logger.LogInformation(
                "Uploaded template content. TenantId={TenantId}, TemplateId={TemplateId}",
                template.TenantId,
                template.Id);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Failed to upload template content. TenantId={TenantId}, TemplateId={TemplateId}",
                template.TenantId,
                template.Id);
            throw;
        }
    }
}
