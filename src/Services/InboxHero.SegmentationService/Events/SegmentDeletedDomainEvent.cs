namespace InboxHero.SegmentationService.Events;

public sealed record SegmentDeletedDomainEvent(
    Guid TenantId,
    Guid Id,
    string Name,
    DateTime CreatedAt,
    DateTime? LastModifiedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public SegmentDeletedDomainEvent(Segment segment)
        : this(
            segment.TenantId,
            segment.Id,
            segment.Name,
            segment.CreatedAt,
            segment.LastModifiedAt,
            DateTime.UtcNow)
    { }

    [JsonConstructor]
    public SegmentDeletedDomainEvent() : this(Guid.Empty, Guid.Empty, string.Empty, default, null, default) { }
}
