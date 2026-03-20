namespace InboxHero.EmailTemplateService.Features.Images.List;

public sealed record ListImagesQuery(int Page, int PageSize) : IRequest<IReadOnlyList<ImageInfo>>;

internal sealed class ListImagesHandler(
    IImageStorageService storage,
    ITenantContext tenantContext) : IRequestHandler<ListImagesQuery, IReadOnlyList<ImageInfo>>
{
    public async Task<IReadOnlyList<ImageInfo>> Handle(ListImagesQuery request, CancellationToken ct)
        => await storage.ListImagesAsync(tenantContext.TenantId, request.Page, request.PageSize, ct);
}
