namespace InboxHero.JourneyService.Infrastructure.Realtime;

public interface IJourneyMetricsSnapshotBuilder
{
    Task<JourneyMetricsSnapshot> BuildAsync(
        Guid tenantId, Guid journeyId, CancellationToken cancellationToken = default);
}
