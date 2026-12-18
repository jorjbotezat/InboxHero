namespace InboxHero.EmailTemplateService.Infrastructure.Thumbnails;

public interface ITemplateThumbnailQueue
{
    bool TryEnqueue(Guid tenantId, Guid templateId);

    IAsyncEnumerable<(Guid TenantId, Guid TemplateId)> DequeueAllAsync(CancellationToken cancellationToken);

    void MarkCompleted(Guid tenantId, Guid templateId);
}
