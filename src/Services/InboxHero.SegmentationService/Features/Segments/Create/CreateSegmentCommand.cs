namespace InboxHero.SegmentationService.Features.Segments.Create;

public sealed record CreateSegmentCommand(
    Guid TenantId,
    string Name,
    Criteria Criteria,
    string? SourcePrompt = null) : IRequest<Segment>;

public sealed class CreateSegmentCommandHandler(
    SegmentationServiceDbContext dbContext,
    ISegmentSearchService searchService,
    ISegmentPromptMemoryService? promptMemoryService = null) : IRequestHandler<CreateSegmentCommand, Segment>
{
    public async Task<Segment> Handle(CreateSegmentCommand request, CancellationToken cancellationToken)
    {
        var segment = new Segment(request.TenantId, request.Name, request.Criteria);

        var count = await searchService.GetContactCountAsync(segment, cancellationToken);
        segment.SetContactCount(count);

        await dbContext.Segments.AddAsync(segment, cancellationToken);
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
