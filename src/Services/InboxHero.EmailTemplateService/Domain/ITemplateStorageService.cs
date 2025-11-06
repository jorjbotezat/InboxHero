namespace InboxHero.EmailTemplateService.Domain;

public interface ITemplateStorageService
{
    Task<string> SaveHtmlAsync(Guid tenantId, Guid templateId, string htmlContent, CancellationToken cancellationToken = default);
    Task<string> SaveBeeFreeJsonAsync(Guid tenantId, Guid templateId, string jsonContent, CancellationToken cancellationToken = default);
    Task<string> GetHtmlAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
    Task<string?> GetBeeFreeJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
    Task DeleteTemplateFilesAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
    Task DeleteBeeFreeJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
}
