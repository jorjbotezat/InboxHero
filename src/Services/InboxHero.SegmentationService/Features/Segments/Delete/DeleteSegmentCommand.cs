namespace InboxHero.SegmentationService.Features.Segments.Delete;

public sealed record DeleteSegmentCommand(Guid TenantId, Guid Id) : IRequest;

public sealed class DeleteSegmentCommandHandler(SegmentationServiceDbContext dbContext) : IRequestHandler<DeleteSegmentCommand>
{
    public async Task Handle(DeleteSegmentCommand request, CancellationToken cancellationToken)
    {
        var segment = await dbContext.Segments.FindAsync([request.Id, request.TenantId], cancellationToken)
            ?? throw new NotFoundException($"Segment with ID {request.Id} not found.");

        segment.AddDomainEvent(new SegmentDeletedDomainEvent(segment));

        dbContext.Segments.Remove(segment);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
