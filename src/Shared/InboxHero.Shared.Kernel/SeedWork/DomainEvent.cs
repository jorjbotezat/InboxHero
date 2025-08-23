namespace InboxHero.Shared.Kernel.SeedWork;
public abstract class DomainEvent
{
    public DateTime OccurredOn { get; private set; } = DateTime.UtcNow;
}
