using InboxHero.Shared.Contracts.Contacts;

namespace InboxHero.SegmentationService.Features.Segments.ListContacts;

public record ListContactsQuery(Guid TenantId, Guid SegmentId, int Page, int PageSize)
    : IRequest<PaginatedResult<ContactSearchDocument>>;

public class ListContactsQueryHandler(ISegmentRepository segmentRepository)
    : IRequestHandler<ListContactsQuery, PaginatedResult<ContactSearchDocument>>
{
    private readonly ISegmentRepository _segmentRepository = segmentRepository;

    public async Task<PaginatedResult<ContactSearchDocument>> Handle(ListContactsQuery request, CancellationToken cancellationToken)
    {
        var segment = await _segmentRepository.GetByIdAsync(request.TenantId, request.SegmentId) ??
            throw new NotFoundException($"Segment with ID {request.SegmentId} not found for Tenant {request.TenantId}");

        var result = await _segmentRepository.GetContactsInSegmentAsync(segment, request.Page, request.PageSize, cancellationToken);

        if (segment.ContactCount != result.TotalCount)
        {
            segment.SetContactCount(result.TotalCount);
            await _segmentRepository.UpdateAsync(segment, cancellationToken);
        }

        return result;
    }
}
