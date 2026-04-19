namespace InboxHero.EmailTemplateService.Infrastructure.Storage;

public interface ITemplateStorageService
{
    Task<string> SaveHtmlAsync(Guid tenantId, Guid templateId, string htmlContent, CancellationToken cancellationToken = default);
    Task<string> SaveDesignJsonAsync(Guid tenantId, Guid templateId, string jsonContent, CancellationToken cancellationToken = default);
    Task<string> GetHtmlAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
    Task<string?> GetDesignJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
    Task DeleteTemplateFilesAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
    Task DeleteDesignJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
}
