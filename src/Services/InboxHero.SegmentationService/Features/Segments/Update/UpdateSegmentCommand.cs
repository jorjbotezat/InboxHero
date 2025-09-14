using Microsoft.AspNetCore.Mvc;

namespace InboxHero.SegmentationService.Features.Segments.Update;

public sealed record UpdateSegmentCommand(Guid TenantId, [FromRoute] Guid id, string name, Criteria criteria) : IRequest<Segment>;

public sealed class UpdateSegmentCommandHandler(SegmentRepository repository) : IRequestHandler<UpdateSegmentCommand, Segment>
{
    private readonly SegmentRepository _repository = repository;
    public async Task<Segment> Handle(UpdateSegmentCommand request, CancellationToken cancellationToken)
    {
        var segment = await _repository.GetByIdAsync(request.TenantId, request.id) ??
            throw new NotFoundException($"Segment with ID {request.id} not found.");

        segment.Update(request.name, request.criteria);

        await _repository.UpdateAsync(segment);

        return segment;
    }
}
