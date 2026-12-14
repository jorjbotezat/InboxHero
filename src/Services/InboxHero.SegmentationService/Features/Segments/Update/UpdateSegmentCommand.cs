namespace InboxHero.SegmentationService.Features.Segments.Update;

public sealed record UpdateSegmentCommand(
    Guid TenantId,
    Guid SegmentId,
    string Name,
    Criteria Criteria,
    string? SourcePrompt = null) : IRequest<Segment>;

public sealed class UpdateSegmentCommandHandler(
    SegmentationServiceDbContext dbContext,
    ISegmentSearchService searchService,
    ISegmentPromptMemoryService? promptMemoryService = null) : IRequestHandler<UpdateSegmentCommand, Segment>
{
    public async Task<Segment> Handle(UpdateSegmentCommand request, CancellationToken cancellationToken)
    {
        var segment = await dbContext.Segments.FindAsync([request.SegmentId, request.TenantId], cancellationToken)
            ?? throw new NotFoundException($"Segment with ID {request.SegmentId} not found for Tenant {request.TenantId}");

        segment.Update(request.Name, request.Criteria);

        var count = await searchService.GetContactCountAsync(segment, cancellationToken);
        segment.SetContactCount(count);

        dbContext.Segments.Update(segment);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(request.SourcePrompt) && promptMemoryService is not null)
        {
            await promptMemoryService.LearnConfirmedPromptAsync(
                request.TenantId,
                request.SourcePrompt,
                request.Criteria,
                cancellationToken);
        }

        return segment;
    }
}
