namespace InboxHero.EmailTemplateService.Features.Templates.Images;

internal sealed class ListTemplateImagesHandler(
    ITemplateStorageService storage,
    ITenantContext tenantContext) : IRequestHandler<ListTemplateImagesQuery, IReadOnlyList<TenantImageResponse>>
{
    public async Task<IReadOnlyList<TenantImageResponse>> Handle(ListTemplateImagesQuery request, CancellationToken ct)
    {
        var images = await storage.ListImagesAsync(tenantContext.TenantId, request.Page, request.PageSize, ct);
        return images
            .Select(i => new TenantImageResponse(i.Id, i.Url, i.FileName, i.SizeBytes, i.UploadedAt))
            .ToList();
    }
}
