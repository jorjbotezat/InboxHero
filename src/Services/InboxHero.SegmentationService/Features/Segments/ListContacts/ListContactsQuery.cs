namespace InboxHero.SegmentationService.Features.Segments.ListContacts;

public record ListContactsQuery(Guid TenantId, Guid SegmentId) : IRequest<IReadOnlyCollection<Contact>> { }

public class ListContactsQueryHandler(ISegmentRepository segmentRepository) : IRequestHandler<ListContactsQuery, IReadOnlyCollection<Contact>>
{
    private readonly ISegmentRepository _segmentRepository = segmentRepository;

    public async Task<IReadOnlyCollection<Contact>> Handle(ListContactsQuery request, CancellationToken cancellationToken)
    {
        var segment = await _segmentRepository.GetByIdAsync(request.TenantId, request.SegmentId) ??
            throw new NotFoundException($"Segment with ID {request.SegmentId} not found for Tenant {request.TenantId}");

        var contacts = await _segmentRepository.GetContactsInSegmentAsync(segment);

        return contacts;
    }
}
