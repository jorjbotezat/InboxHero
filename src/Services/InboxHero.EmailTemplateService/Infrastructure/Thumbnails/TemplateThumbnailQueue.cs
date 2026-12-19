namespace InboxHero.EmailTemplateService.Infrastructure.Thumbnails;

public sealed class TemplateThumbnailQueue : ITemplateThumbnailQueue
{
    private const int DefaultCapacity = 128;

    private readonly Channel<(Guid TenantId, Guid TemplateId)> _channel;
    private readonly ConcurrentDictionary<(Guid TenantId, Guid TemplateId), byte> _pending = new();

    [ActivatorUtilitiesConstructor]
    public TemplateThumbnailQueue() : this(DefaultCapacity)
    {
    }

    internal TemplateThumbnailQueue(int capacity)
    {
        _channel = Channel.CreateBounded<(Guid, Guid)>(
            new BoundedChannelOptions(capacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true
            },
            itemDropped: dropped => _pending.TryRemove(dropped, out _));
    }

    public bool TryEnqueue(Guid tenantId, Guid templateId)
    {
        if (tenantId == Guid.Empty || templateId == Guid.Empty)
        {
            return false;
        }

        var key = (tenantId, templateId);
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

    public IAsyncEnumerable<(Guid TenantId, Guid TemplateId)> DequeueAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);

    public void MarkCompleted(Guid tenantId, Guid templateId) =>
        _pending.TryRemove((tenantId, templateId), out _);
}
