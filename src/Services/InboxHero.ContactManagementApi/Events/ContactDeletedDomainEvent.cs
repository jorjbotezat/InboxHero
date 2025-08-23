namespace InboxHero.ContactManagementApi.Events;

internal class ContactDeletedDomainEvent(Contact contact) : DomainEvent
{
    public Contact Contact { get; } = contact;
}
