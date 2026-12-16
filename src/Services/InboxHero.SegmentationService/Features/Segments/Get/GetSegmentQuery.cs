namespace InboxHero.SegmentationService.Features.Segments.Get;

public sealed record GetSegmentQuery(Guid tenantId, Guid SegmentId) : IRequest<Segment>;

public sealed class GetSegmentQueryHandler(SegmentationServiceDbContext dbContext) : IRequestHandler<GetSegmentQuery, Segment>
{
    public async Task<Segment> Handle(GetSegmentQuery request, CancellationToken cancellationToken)
    {
        var segment = await dbContext.SegmentsForTenant(request.tenantId)
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.SegmentId, cancellationToken)
            ?? throw new NotFoundException($"Segment with ID {request.SegmentId} not found.");

        return segment;
    }
}
