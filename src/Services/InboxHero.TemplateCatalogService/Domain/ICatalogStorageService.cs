namespace InboxHero.TemplateCatalogService.Domain;

public interface ICatalogStorageService
{
    Task<string> SaveHtmlAsync(Guid templateId, string htmlContent, CancellationToken cancellationToken = default);
    Task<string> SaveDesignJsonAsync(Guid templateId, string jsonContent, CancellationToken cancellationToken = default);
    Task<string> GetHtmlAsync(Guid templateId, CancellationToken cancellationToken = default);
    Task<string?> GetDesignJsonAsync(Guid templateId, CancellationToken cancellationToken = default);
    Task DeleteTemplateFilesAsync(Guid templateId, CancellationToken cancellationToken = default);
}
