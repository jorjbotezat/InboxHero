namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class CampaignRecipientPersistenceQueue : ICampaignRecipientPersistenceQueue
{
    private readonly Channel<CampaignStartedDomainEvent> _channel;
    private readonly ConcurrentDictionary<(Guid TenantId, Guid CampaignId), byte> _pending = new();

    public CampaignRecipientPersistenceQueue(int capacity = 256)
    {
        _channel = Channel.CreateBounded<CampaignStartedDomainEvent>(
            new BoundedChannelOptions(capacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true
            });
    }

    public async ValueTask EnqueueAsync(
        CampaignStartedDomainEvent campaignEvent,
        CancellationToken cancellationToken = default)
    {
        var key = (campaignEvent.TenantId, campaignEvent.Id);
        if (!_pending.TryAdd(key, 0))
        {
            return;
        }

        try
        {
            await _channel.Writer.WriteAsync(campaignEvent, cancellationToken);
        }
        catch
        {
            _pending.TryRemove(key, out _);
            throw;
        }
    }

    public IAsyncEnumerable<CampaignStartedDomainEvent> DequeueAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);

    public void MarkCompleted(Guid tenantId, Guid campaignId) =>
        _pending.TryRemove((tenantId, campaignId), out _);
}
