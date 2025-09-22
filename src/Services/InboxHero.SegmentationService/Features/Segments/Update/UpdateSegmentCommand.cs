using Microsoft.AspNetCore.Mvc;

namespace InboxHero.SegmentationService.Features.Segments.Update;

public sealed record UpdateSegmentCommand(Guid TenantId, [FromRoute] Guid id, string name, Criteria criteria) : IRequest<Segment>;

public sealed class UpdateSegmentCommandHandler(ISegmentRepository repository) : IRequestHandler<UpdateSegmentCommand, Segment>
{
    public async Task<Segment> Handle(UpdateSegmentCommand request, CancellationToken cancellationToken)
    {
        var segment = await repository.GetByIdAsync(request.TenantId, request.id) ??
            throw new NotFoundException($"Segment with ID {request.id} not found.");

        segment.Update(request.name, request.criteria);

        await repository.UpdateAsync(segment);

        return segment;
    }
}
