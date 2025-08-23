namespace InboxHero.ContactManagementApi.Events;

public class ContactUpdatedDomainEvent(Contact contact) : DomainEvent
{
    public Contact Contact { get; } = contact;
}
