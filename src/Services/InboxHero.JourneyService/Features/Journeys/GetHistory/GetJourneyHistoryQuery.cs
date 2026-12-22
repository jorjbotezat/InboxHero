namespace InboxHero.JourneyService.Features.Journeys.GetHistory;

public sealed record GetJourneyHistoryQuery(Guid TenantId, Guid JourneyId)
    : IRequest<IReadOnlyList<JourneyHistoryItem>>;

public sealed class GetJourneyHistoryQueryHandler(IJourneyHistoryReader historyReader)
    : IRequestHandler<GetJourneyHistoryQuery, IReadOnlyList<JourneyHistoryItem>>
{
    public async Task<IReadOnlyList<JourneyHistoryItem>> Handle(
        GetJourneyHistoryQuery request,
        CancellationToken cancellationToken)
    {
        var entries = await historyReader.GetHistoryAsync(request.TenantId, request.JourneyId, cancellationToken);
        return
        [
            .. entries.Select(e => new JourneyHistoryItem(
                e.JourneyId,
                e.Name,
                e.Description,
                e.Status,
                e.ReEnrollmentPolicy,
                e.ActiveVersionNumber,
                e.ValidFromUtc,
                e.ValidToUtc,
                e.PublishedAt,
                e.StoppedAt))
        ];
    }
}
