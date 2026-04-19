using InboxHero.SegmentationService.Events;

namespace InboxHero.SegmentationService.Domain;

public sealed class Segment : AuditableEntity, IAggregateRoot
{
    public string Name { get; private set; } = null!;
    public Criteria Criteria { get; private set; } = null!;
    public long ContactCount { get; private set; }
    public DateTime? ContactCountUpdatedAt { get; private set; }

    public Segment(Guid tenantId, string name, Criteria criteria)
    {
        TenantId = tenantId;
        Name = name;
        Criteria = criteria;

        AddDomainEvent(new SegmentCreatedDomainEvent(this));
    }

    internal void Update(string name, Criteria criteria)
    {
        Name = name;
        Criteria = criteria;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new SegmentUpdatedDomainEvent(this));
    }

    internal void SetContactCount(long count)
    {
        ContactCount = count < 0 ? 0 : count;
        ContactCountUpdatedAt = DateTime.UtcNow;
    }
}
