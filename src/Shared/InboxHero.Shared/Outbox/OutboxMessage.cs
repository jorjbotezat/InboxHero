namespace InboxHero.Shared.Outbox;
public class OutboxMessage
{
    public Guid TenantId { get; set; }
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Type { get; set; } = default!;
    public string Payload { get; set; } = default!;
    public DateTime OccurredOn { get; set; } = DateTime.UtcNow;
    public bool Processed { get; set; } = false;
}
