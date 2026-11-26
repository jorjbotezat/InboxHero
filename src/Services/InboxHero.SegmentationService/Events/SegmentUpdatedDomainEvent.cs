namespace InboxHero.SegmentationService.Events;

public sealed record SegmentUpdatedDomainEvent(
    Guid TenantId,
    Guid Id,
    string Name,
    DateTime? LastModifiedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public SegmentUpdatedDomainEvent(Segment segment)
        : this(
            segment.TenantId,
            segment.Id,
            segment.Name,
            segment.LastModifiedAt,
            DateTime.UtcNow)
    { }

    [JsonConstructor]
    public SegmentUpdatedDomainEvent() : this(Guid.Empty, Guid.Empty, string.Empty, null, default) { }
}
