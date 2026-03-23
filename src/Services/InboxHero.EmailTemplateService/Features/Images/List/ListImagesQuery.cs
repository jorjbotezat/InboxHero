namespace InboxHero.EmailTemplateService.Features.Images.List;

public sealed record ListImagesQuery(int Page, int PageSize) : IRequest<PaginatedResult<ImageInfo>>;

internal sealed class ListImagesHandler(
    IImageStorageService storage,
    ITenantContext tenantContext) : IRequestHandler<ListImagesQuery, PaginatedResult<ImageInfo>>
{
    public async Task<PaginatedResult<ImageInfo>> Handle(ListImagesQuery request, CancellationToken ct)
    {
        var items = await storage.ListImagesAsync(tenantContext.TenantId, request.Page, request.PageSize, ct);
        var total = await storage.CountImagesAsync(tenantContext.TenantId, ct);
        return PaginatedResult<ImageInfo>.Create(items, request.Page, request.PageSize, total);
    }
}
