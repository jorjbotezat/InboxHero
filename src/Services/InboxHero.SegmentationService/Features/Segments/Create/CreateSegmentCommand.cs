namespace InboxHero.SegmentationService.Features.Segments.Create;

public sealed record CreateSegmentCommand(
    Guid TenantId,
    string Name,
    Criteria Criteria,
    string? SourcePrompt = null) : IRequest<CreateSegmentResponse>;

public sealed class CreateSegmentCommandHandler(
    SegmentationServiceDbContext dbContext,
    ISegmentSearchService searchService,
    ISegmentPromptMemoryService? promptMemoryService = null) : IRequestHandler<CreateSegmentCommand, CreateSegmentResponse>
{
    public async Task<CreateSegmentResponse> Handle(CreateSegmentCommand request, CancellationToken cancellationToken)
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

        return new CreateSegmentResponse(segment);
    }
}
