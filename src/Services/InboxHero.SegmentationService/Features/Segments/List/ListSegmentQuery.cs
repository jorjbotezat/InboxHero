namespace InboxHero.SegmentationService.Features.Segments.List;

public sealed record ListSegmentQuery(Guid TenantId, int Page, int PageSize) : IRequest<PaginatedResult<Segment>>;

public sealed class ListSegmentQueryHandler(ISegmentRepository repository)
    : IRequestHandler<ListSegmentQuery, PaginatedResult<Segment>>
{
    public async Task<PaginatedResult<Segment>> Handle(ListSegmentQuery request, CancellationToken cancellationToken) =>
        await repository.GetPagedByTenantIdAsync(request.TenantId, request.Page, request.PageSize, cancellationToken);
}
