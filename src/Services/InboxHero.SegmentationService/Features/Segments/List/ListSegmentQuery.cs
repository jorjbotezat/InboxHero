namespace InboxHero.SegmentationService.Features.Segments.List;

public sealed record ListSegmentQuery(Guid TenantId, int Page, int PageSize) : IRequest<PaginatedResult<Segment>>;

public sealed class ListSegmentQueryHandler(SegmentationServiceDbContext dbContext)
    : IRequestHandler<ListSegmentQuery, PaginatedResult<Segment>>
{
    public async Task<PaginatedResult<Segment>> Handle(ListSegmentQuery request, CancellationToken cancellationToken)
    {
        var page = request.Page < 1 ? 1 : request.Page;
        var pageSize = request.PageSize < 1 ? 10 : Math.Min(request.PageSize, 100);

        var query = dbContext.Segments
            .AsNoTracking()
            .WithTenantPartitionKey(dbContext, request.TenantId)
            .Where(s => s.TenantId == request.TenantId);

        var total = await query.LongCountAsync(cancellationToken);
        if (total == 0)
        {
            return PaginatedResult<Segment>.Empty(page, pageSize);
        }

        var skip = (page - 1) * pageSize;
        if (skip >= total)
        {
            return PaginatedResult<Segment>.Empty(page, pageSize);
        }

        var items = await query
            .OrderBy(s => s.CreatedAt)
            .ThenBy(s => s.Id)
            .Skip(skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return PaginatedResult<Segment>.Create(items, page, pageSize, total);
    }
}
