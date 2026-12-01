namespace InboxHero.EmailTemplateService.Domain;

public interface ITemplateThumbnailGenerator
{
    Task<byte[]?> GenerateThumbnailAsync(Guid tenantId, string htmlContent, CancellationToken ct = default);
    Task<string> InlineTenantImagesAsync(Guid tenantId, string htmlContent, CancellationToken ct = default);
}
