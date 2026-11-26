namespace InboxHero.EmailTemplateService.Features.Images.Upload;

public sealed record UploadTemplateImageCommand(
    Stream ImageStream,
    string OriginalFileName,
    string ContentType,
    long FileSize) : IRequest<ImageInfo>;

internal sealed class UploadTemplateImageCommandHandler(
    IImageStorageService storage,
    ITenantContext tenantContext) : IRequestHandler<UploadTemplateImageCommand, ImageInfo>
{
    public async Task<ImageInfo> Handle(UploadTemplateImageCommand request, CancellationToken cancellationToken)
    {
        return await storage.UploadImageAsync(
            tenantContext.TenantId,
            request.ImageStream,
            request.OriginalFileName,
            request.ContentType,
            cancellationToken);
    }
}
