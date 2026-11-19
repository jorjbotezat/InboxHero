namespace InboxHero.ContactManagementApi.Events;

public sealed record ContactImportJobQueuedEvent(
    Guid TenantId,
    Guid JobId,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    [JsonConstructor]
    public ContactImportJobQueuedEvent()
        : this(default, default, default) { }
}
