namespace InboxHero.JourneyService.Infrastructure.History;

public interface IJourneyHistoryReader
{
    Task<IReadOnlyList<JourneyHistoryEntry>> GetHistoryAsync(
        Guid tenantId,
        Guid journeyId,
        CancellationToken cancellationToken = default);
}
