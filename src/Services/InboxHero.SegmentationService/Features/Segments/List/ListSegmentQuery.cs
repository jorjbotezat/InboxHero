namespace InboxHero.SegmentationService.Features.Segments.List;

public sealed record ListSegmentQuery(Guid TenantId) : IRequest<IReadOnlyCollection<Segment>>;

public sealed class ListSegmentQueryHandler(ISegmentRepository repository) : IRequestHandler<ListSegmentQuery, IReadOnlyCollection<Segment>>
{
    public async Task<IReadOnlyCollection<Segment>> Handle(ListSegmentQuery request, CancellationToken cancellationToken)
    {
        var segments = await repository.GetAllByTenantIdAsync(request.TenantId);

        return segments;
    }
}
