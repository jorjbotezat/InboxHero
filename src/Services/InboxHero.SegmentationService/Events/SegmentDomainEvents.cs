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
