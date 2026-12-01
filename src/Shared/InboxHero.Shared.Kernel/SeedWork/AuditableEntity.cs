namespace InboxHero.Shared.Kernel.SeedWork;

public abstract class AuditableEntity : Entity
{
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastModifiedAt { get; set; }
    public Guid Version { get; set; } = Guid.CreateVersion7();
}
