namespace InboxHero.SegmentationService.Features.Segments.Preview;

public sealed record PreviewSegmentQuery(
    Guid TenantId,
    Criteria Criteria) : IRequest<PreviewSegmentResponse>;

public sealed class PreviewSegmentQueryHandler(
    ISegmentSearchService searchService) : IRequestHandler<PreviewSegmentQuery, PreviewSegmentResponse>
{
    public async Task<PreviewSegmentResponse> Handle(
        PreviewSegmentQuery request,
        CancellationToken cancellationToken)
    {
        var count = await searchService.GetContactCountAsync(request.TenantId, request.Criteria, cancellationToken);
        return new PreviewSegmentResponse(count);
    }
}
