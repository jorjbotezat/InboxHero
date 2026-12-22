namespace InboxHero.CampaignService.Features.Campaigns.List;

public sealed record ListCampaignsQuery(
    Guid TenantId,
    int Page,
    int PageSize,
    CampaignStatus? Status,
    DateTime? FromDate,
    DateTime? ToDate,
    CampaignKind? Kind = null) : IRequest<PaginatedResult<Campaign>>;

public sealed class ListCampaignsQueryHandler(
    CampaignDbContext dbContext) : IRequestHandler<ListCampaignsQuery, PaginatedResult<Campaign>>
{
    public async Task<PaginatedResult<Campaign>> Handle(ListCampaignsQuery request, CancellationToken cancellationToken)
    {
        var query = dbContext.Campaigns
            .AsNoTracking()
            .Where(c => c.TenantId == request.TenantId);

        if (request.Status.HasValue)
        {
            query = query.Where(c => c.Status == request.Status.Value);
        }

        if (request.Kind.HasValue)
        {
            query = query.Where(c => c.Kind == request.Kind.Value);
        }

        if (request.FromDate.HasValue)
        {
            query = query.Where(c => c.CreatedAt >= request.FromDate.Value);
        }

        if (request.ToDate.HasValue)
        {
            query = query.Where(c => c.CreatedAt <= request.ToDate.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(c => c.CreatedAt)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        return new PaginatedResult<Campaign>(items, request.Page, request.PageSize, totalCount);
    }
}
