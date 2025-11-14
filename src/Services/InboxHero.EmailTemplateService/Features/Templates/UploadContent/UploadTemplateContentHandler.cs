namespace InboxHero.EmailTemplateService.Features.Templates.UploadContent;

public sealed record UploadTemplateContentCommand(
    Guid TenantId,
    Guid TemplateId,
    string Html,
    string? BeeFreeJson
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
            throw new NotFoundException($"Template with ID {request.TemplateId} not found");

        try
        {
            // 2. Upload HTML to blob storage
            await storageService.SaveHtmlAsync(
                template.TenantId,
                template.Id,
                request.Html,
                cancellationToken);

            // 3. Handle BeeFree JSON
            if (!string.IsNullOrWhiteSpace(request.BeeFreeJson))
            {
                // Upload BeeFree JSON
                await storageService.SaveBeeFreeJsonAsync(
                    template.TenantId,
                    template.Id,
                    request.BeeFreeJson,
                    cancellationToken);

                // Ensure template is marked as BeeFree template
                template.EnableBeeFreeTemplate();
            }
            else if (template.BeeFreeJsonBlobPath is not null)
            {
                // User cleared BeeFree content, delete blob
                await storageService.DeleteBeeFreeJsonAsync(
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
