namespace InboxHero.ContactManagementApi.Events;

public sealed class ContactCreatedDomainEvent(Contact contact) : DomainEvent
{
    public Contact Contact { get; } = contact;
}
