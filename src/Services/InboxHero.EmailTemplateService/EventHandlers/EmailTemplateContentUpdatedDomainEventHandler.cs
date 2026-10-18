using InboxHero.EmailTemplateService.Domain;
using InboxHero.EmailTemplateService.Events;

namespace InboxHero.EmailTemplateService.EventHandlers;

public sealed class EmailTemplateContentUpdatedDomainEventHandler(
    EmailTemplateDbContext dbContext,
    ITemplateStorageService storageService,
    ITemplateThumbnailGenerator thumbnailGenerator,
    ILogger<EmailTemplateContentUpdatedDomainEventHandler> logger) : IRequestHandler<EmailTemplateContentUpdatedDomainEvent>
{
    public async Task Handle(EmailTemplateContentUpdatedDomainEvent notification, CancellationToken cancellationToken)
    {
        var template = await dbContext.EmailTemplates
            .FirstOrDefaultAsync(t => t.Id == notification.Id && t.TenantId == notification.TenantId, cancellationToken);

        if (template is null)
        {
            logger.LogWarning(
                "Template {TemplateId} not found for tenant {TenantId} when handling EmailTemplateContentUpdatedDomainEvent",
                notification.Id,
                notification.TenantId);
            return;
        }

        var html = await storageService.GetHtmlAsync(notification.TenantId, notification.Id, cancellationToken);
        if (string.IsNullOrWhiteSpace(html))
        {
            logger.LogWarning(
                "No HTML content found for template {TemplateId} tenant {TenantId}",
                notification.Id,
                notification.TenantId);
            return;
        }

        var thumbnailBytes = await thumbnailGenerator.GenerateThumbnailAsync(notification.TenantId, html, cancellationToken);
        if (thumbnailBytes is not null && thumbnailBytes.Length > 0)
        {
            var blobPath = await storageService.SaveThumbnailAsync(notification.TenantId, notification.Id, thumbnailBytes, cancellationToken);
            template.SetThumbnail(blobPath);
            await dbContext.SaveChangesAsync(cancellationToken);

            logger.LogInformation(
                "Generated and saved thumbnail for template {TemplateId} tenant {TenantId} at {BlobPath}",
                notification.Id,
                notification.TenantId,
                blobPath);
        }
    }
}
