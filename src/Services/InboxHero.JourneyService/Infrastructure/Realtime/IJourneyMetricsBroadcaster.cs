namespace InboxHero.JourneyService.Infrastructure.Realtime;

public interface IJourneyMetricsBroadcaster
{
    IAsyncEnumerable<JourneyMetricsSnapshot> SubscribeAsync(
        Guid tenantId, Guid journeyId, CancellationToken cancellationToken = default);

    void Publish(Guid tenantId, Guid journeyId, JourneyMetricsSnapshot snapshot);
}
