namespace InboxHero.Shared.Kernel.SeedWork;

public abstract record DomainEvent
{
    public DateTime OccurredOn { get; private set; } = DateTime.UtcNow;
}
