namespace InboxHero.SegmentationService.Events;

public sealed record SegmentCreatedDomainEvent(
    Guid TenantId,
    Guid Id,
    string Name,
    DateTime CreatedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public SegmentCreatedDomainEvent(Segment segment)
        : this(
            segment.TenantId,
            segment.Id,
            segment.Name,
            segment.CreatedAt,
            DateTime.UtcNow)
    { }

    [JsonConstructor]
    public SegmentCreatedDomainEvent() : this(Guid.Empty, Guid.Empty, string.Empty, default, default) { }
}
