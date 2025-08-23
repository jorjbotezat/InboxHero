namespace InboxHero.Shared.Kernel.SeedWork;
public abstract class Entity : HasDomainEventsBase
{
    public Guid TenantId { get; init; }
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public abstract string Type { get; }
}
