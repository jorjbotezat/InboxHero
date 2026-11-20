using System.Collections.Concurrent;
using System.Threading.Channels;

namespace InboxHero.AnalyticsService.Infrastructure.AI;

public sealed class CampaignExecutiveSummaryQueue : ICampaignExecutiveSummaryQueue
{
    private readonly Channel<(Guid TenantId, Guid CampaignId)> _channel;
    private readonly ConcurrentDictionary<(Guid TenantId, Guid CampaignId), byte> _pending = new();

    public CampaignExecutiveSummaryQueue()
    {
        _channel = Channel.CreateBounded<(Guid, Guid)>(
            new BoundedChannelOptions(256)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true
            },
            itemDropped: dropped => _pending.TryRemove(dropped, out _));
    }

    public bool TryEnqueue(Guid tenantId, Guid campaignId)
    {
        var key = (tenantId, campaignId);
        if (!_pending.TryAdd(key, 0))
        {
            return false;
        }

        if (_channel.Writer.TryWrite(key))
        {
            return true;
        }

        _pending.TryRemove(key, out _);
        return false;
    }

    public IAsyncEnumerable<(Guid TenantId, Guid CampaignId)> DequeueAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);

    public void MarkCompleted(Guid tenantId, Guid campaignId) =>
        _pending.TryRemove((tenantId, campaignId), out _);
}
