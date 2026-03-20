namespace InboxHero.EmailTemplateService.Domain;

public interface IImageStorageService
{
    Task<ImageInfo> UploadImageAsync(Guid tenantId, Stream imageStream, string originalFileName, string contentType, CancellationToken ct = default);
    Task<IReadOnlyList<ImageInfo>> ListImagesAsync(Guid tenantId, int page, int pageSize, CancellationToken ct = default);
    Task DeleteImageAsync(Guid tenantId, Guid imageId, CancellationToken ct = default);
}
