namespace InboxHero.ContactManagementApi.Events;

public sealed record ContactImportJobQueuedEvent(
    Guid TenantId,
    Guid JobId,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    [JsonConstructor]
    public ContactImportJobQueuedEvent()
        : this(Guid.Empty, Guid.Empty, default) { }
}
