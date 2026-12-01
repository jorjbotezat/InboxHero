namespace InboxHero.SegmentationService.Features.Segments.Export.Start;

public sealed record StartSegmentExportCommand(
    Guid TenantId,
    Guid SegmentId) : IRequest<StartSegmentExportResponse>;

public sealed class StartSegmentExportCommandHandler(
    SegmentationServiceDbContext dbContext,
    IExportJobCoordinator coordinator,
    Channel<SegmentExportWorkItem> workChannel) : IRequestHandler<StartSegmentExportCommand, StartSegmentExportResponse>
{
    public async Task<StartSegmentExportResponse> Handle(
        StartSegmentExportCommand request,
        CancellationToken cancellationToken)
    {
        IQueryable<Segment> query = dbContext.Segments.AsNoTracking();
        if (dbContext.Database.IsCosmos())
        {
            query = query.WithPartitionKey(request.TenantId);
        }

        var segment = await query
            .FirstOrDefaultAsync(
                s => s.Id == request.SegmentId && s.TenantId == request.TenantId,
                cancellationToken)
            ?? throw new NotFoundException($"Segment with ID {request.SegmentId} not found.");

        long? estimatedTotal = segment.ContactCount > 0 ? segment.ContactCount : null;
        var snapshot = coordinator.CreateJob(request.TenantId, totalRows: estimatedTotal);

        var workItem = new SegmentExportWorkItem(snapshot.JobId, request.TenantId, segment.Id);
        await workChannel.Writer.WriteAsync(workItem, cancellationToken);

        return new StartSegmentExportResponse(snapshot.JobId);
    }
}
