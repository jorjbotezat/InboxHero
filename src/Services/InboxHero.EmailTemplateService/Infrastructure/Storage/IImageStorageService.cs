namespace InboxHero.EmailTemplateService.Infrastructure.Storage;

public interface IImageStorageService
{
    Task<ImageInfo> UploadImageAsync(Guid tenantId, Stream imageStream, string originalFileName, string contentType, CancellationToken ct = default);
    Task<IReadOnlyList<ImageInfo>> ListImagesAsync(Guid tenantId, int page, int pageSize, CancellationToken ct = default);
    Task<int> CountImagesAsync(Guid tenantId, CancellationToken ct = default);
    Task<ImageStreamResult?> GetImageStreamAsync(Guid tenantId, Guid imageId, CancellationToken ct = default);
    Task DeleteImageAsync(Guid tenantId, Guid imageId, CancellationToken ct = default);
}
