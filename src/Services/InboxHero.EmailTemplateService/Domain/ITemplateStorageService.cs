namespace InboxHero.EmailTemplateService.Domain;

public sealed record TenantImageInfo(Guid Id, string Url, string FileName, long SizeBytes, DateTimeOffset UploadedAt);

public interface ITemplateStorageService
{
    Task<string> SaveHtmlAsync(Guid tenantId, Guid templateId, string htmlContent, CancellationToken cancellationToken = default);
    Task<string> SaveDesignJsonAsync(Guid tenantId, Guid templateId, string jsonContent, CancellationToken cancellationToken = default);
    Task<string> GetHtmlAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
    Task<string?> GetDesignJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
    Task DeleteTemplateFilesAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);
    Task DeleteDesignJsonAsync(Guid tenantId, Guid templateId, CancellationToken cancellationToken = default);

    Task<string> UploadImageAsync(Guid tenantId, Stream imageStream, string originalFileName, string contentType, CancellationToken ct = default);
    Task<IReadOnlyList<TenantImageInfo>> ListImagesAsync(Guid tenantId, int page, int pageSize, CancellationToken ct = default);
    Task DeleteImageAsync(Guid tenantId, Guid imageId, CancellationToken ct = default);
}
