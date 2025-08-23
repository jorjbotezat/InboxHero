using InboxHero.Shared.Outbox;

namespace InboxHero.ContactManagementApi.Infrastructure;

public class ContacServiceOutboxMessage : OutboxMessage
{
    public Guid TenantId { get; set; }
    public Guid ContactId { get; set; }
}
