namespace InboxHero.Shared.Kernel.SeedWork;
public abstract class Entity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public abstract string Type { get; }
}
