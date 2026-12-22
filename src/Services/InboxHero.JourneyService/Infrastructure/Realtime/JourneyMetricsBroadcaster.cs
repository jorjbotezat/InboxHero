namespace InboxHero.JourneyService.Infrastructure.Realtime;

public sealed class JourneyMetricsBroadcaster : IJourneyMetricsBroadcaster, IDisposable
{
    private readonly ChannelSubscriberHub<(Guid TenantId, Guid JourneyId), JourneyMetricsSnapshot> _hub;

    public JourneyMetricsBroadcaster(
        ILogger<JourneyMetricsBroadcaster> logger,
        IConnectionMultiplexer? redis = null)
    {
        IChannelBackplane<(Guid TenantId, Guid JourneyId), JourneyMetricsSnapshot>? backplane = redis is not null
            ? new RedisChannelBackplane<(Guid TenantId, Guid JourneyId), JourneyMetricsSnapshot>(
                redis,
                "inboxhero:journeys:metrics",
                static key => $"{key.TenantId:N}:{key.JourneyId:N}",
                JourneyServiceJsonContext.Default.JourneyMetricsSnapshot,
                logger)
            : null;

        _hub = new ChannelSubscriberHub<(Guid TenantId, Guid JourneyId), JourneyMetricsSnapshot>(
            capacity: 64,
            backplane: backplane,
            logger: logger);
    }

    public IAsyncEnumerable<JourneyMetricsSnapshot> SubscribeAsync(
        Guid tenantId, Guid journeyId, CancellationToken cancellationToken = default) =>
        _hub.SubscribeAsync((tenantId, journeyId), cancellationToken);

    public void Publish(Guid tenantId, Guid journeyId, JourneyMetricsSnapshot snapshot) =>
        _hub.Publish((tenantId, journeyId), snapshot);

    public void Dispose() => _hub.Dispose();
}
