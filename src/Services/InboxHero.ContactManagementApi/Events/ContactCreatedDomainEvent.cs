namespace InboxHero.ContactManagementApi.Events;

public sealed class ContactCreatedDomainEvent : DomainEvent, IRequest
{

    [JsonConstructor]
    public ContactCreatedDomainEvent() { }

    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Email { get; set; } = default!;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastModifiedAt { get; set; }

    public ContactCreatedDomainEvent(Contact contact)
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
