namespace InboxHero.SegmentationService.Features.Segments.ListContacts;

public sealed record ListContactsQuery(Guid TenantId, Guid SegmentId, int Page, int PageSize)
    : IRequest<PaginatedResult<ContactSearchDocument>>;

public sealed class ListContactsQueryHandler(
    SegmentationServiceDbContext dbContext,
    ISegmentSearchService searchService)
    : IRequestHandler<ListContactsQuery, PaginatedResult<ContactSearchDocument>>
{
    public async Task<PaginatedResult<ContactSearchDocument>> Handle(ListContactsQuery request, CancellationToken cancellationToken)
    {
        var segment = await dbContext.Segments.FindAsync([request.SegmentId, request.TenantId], cancellationToken)
            ?? throw new NotFoundException($"Segment with ID {request.SegmentId} not found for Tenant {request.TenantId}");

        var result = await searchService.GetContactsAsync(segment, request.Page, request.PageSize, cancellationToken);

        if (segment.ContactCount != result.TotalCount)
        {
            segment.SetContactCount(result.TotalCount);
            dbContext.Segments.Update(segment);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
