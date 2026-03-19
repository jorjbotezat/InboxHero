namespace InboxHero.EmailTemplateService.Features.Templates.Images;

internal sealed class UploadTemplateImageHandler(
    ITemplateStorageService storage,
    ITenantContext tenantContext) : IRequestHandler<UploadTemplateImageCommand, UploadImageResult>
{
    public async Task<UploadImageResult> Handle(UploadTemplateImageCommand request, CancellationToken ct)
    {
        var url = await storage.UploadImageAsync(
            tenantContext.TenantId,
            request.ImageStream,
            request.OriginalFileName,
            request.ContentType,
            ct);

        return new UploadImageResult(url);
    }
}
