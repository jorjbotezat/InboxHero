namespace InboxHero.SegmentationService.Features.Segments.Get;

public sealed record GetSegmentQuery(Guid tenantId, Guid SegmentId) : IRequest<Segment>;

public sealed class GetSegmentQueryHandler(SegmentRepository repository) : IRequestHandler<GetSegmentQuery, Segment>
{
    public async Task<Segment> Handle(GetSegmentQuery request, CancellationToken cancellationToken)
    {
        var segment = await repository.GetByIdAsync(request.tenantId, request.SegmentId)
            ?? throw new NotFoundException($"Segment with ID {request.SegmentId} not found.");

        return segment;
    }
}
