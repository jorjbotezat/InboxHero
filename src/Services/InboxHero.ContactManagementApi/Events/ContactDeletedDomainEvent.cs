namespace InboxHero.ContactManagementApi.Events;

public class ContactDeletedDomainEvent : DomainEvent, IRequest
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Email { get; set; } = default!;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastModifiedAt { get; set; }

    [JsonConstructor]
    public ContactDeletedDomainEvent()
    {

    }
    public ContactDeletedDomainEvent(Contact contact)
    {
        TenantId = contact.TenantId;
        Id = contact.Id;
        Email = contact.Email.Value;
        FirstName = contact.FirstName;
        LastName = contact.LastName;
        CreatedAt = contact.CreatedAt;
        LastModifiedAt = contact.LastModifiedAt;
    }
}
