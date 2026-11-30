namespace InboxHero.AnalyticsService.Infrastructure;

public interface ITrackingEventPublisher
{
    ValueTask EnqueueEventAsync(AnalyticsEventIngested evt, CancellationToken ct = default);
}
