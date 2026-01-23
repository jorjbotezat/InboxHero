namespace InboxHero.SegmentationService.Features.Segments.Update;

public sealed record UpdateSegmentCommand(Guid TenantId, Guid SegmentId, string Name, Criteria Criteria) : IRequest<Segment>;

public sealed class UpdateSegmentCommandHandler(ISegmentRepository repository) : IRequestHandler<UpdateSegmentCommand, Segment>
{
    public async Task<Segment> Handle(UpdateSegmentCommand request, CancellationToken cancellationToken)
    {
        var segment = await repository.GetByIdAsync(request.TenantId, request.SegmentId, cancellationToken)
            ?? throw new NotFoundException($"Segment with ID {request.SegmentId} not found for Tenant {request.TenantId}");

        segment.Update(request.Name, request.Criteria);

        var count = await repository.GetContactCountInSegmentAsync(segment, cancellationToken);
        segment.SetContactCount(count);

        await repository.UpdateAsync(segment, cancellationToken);

        return segment;
    }
}
