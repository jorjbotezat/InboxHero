namespace InboxHero.SegmentationService.Domain;

public sealed class Segment : AuditableEntity
{
    public string Name { get; private set; } = null!;

    public Criteria Criteria { get; private set; } = null!;

    public Segment(Guid tenantId, string name, Criteria criteria)
    {
        TenantId = tenantId;
        Name = name;
        Criteria = criteria;
    }

    internal void Update(string name, Criteria criteria)
    {
        Name = name;
        Criteria = criteria;
    }
}
