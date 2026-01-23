namespace InboxHero.SegmentationService.Features.Segments.Create;

public sealed record CreateSegmentCommand(Guid TenantId, string Name, Criteria Criteria) : IRequest<Segment>;

public sealed class CreateSegmentCommandHandler(ISegmentRepository repository) : IRequestHandler<CreateSegmentCommand, Segment>
{
    public async Task<Segment> Handle(CreateSegmentCommand request, CancellationToken cancellationToken)
    {
        var segment = new Segment(request.TenantId, request.Name, request.Criteria);

        var count = await repository.GetContactCountInSegmentAsync(segment, cancellationToken);
        segment.SetContactCount(count);

        await repository.AddAsync(segment, cancellationToken);

        return segment;
    }
}
