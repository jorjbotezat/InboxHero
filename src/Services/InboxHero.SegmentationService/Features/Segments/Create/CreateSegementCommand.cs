namespace InboxHero.SegmentationService.Features.Segments.Create;
public sealed record CreateSegmentCommand(Guid TenantId, string Name, Criteria Criteria) : IRequest<Segment>;

public class CreateSegmentCommandHandler(ISegmentRepository repository) : IRequestHandler<CreateSegmentCommand, Segment>
{
    public async Task<Segment> Handle(CreateSegmentCommand request, CancellationToken cancellationToken)
    {
        var segment = new Segment(request.TenantId, request.Name, request.Criteria);

        await repository.AddAsync(segment);

        return segment;
    }
}
