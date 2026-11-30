namespace InboxHero.ContactManagementApi.Events;

public sealed record ContactCreatedDomainEvent(
    Guid TenantId,
    Guid Id,
    string Email,
    string? FirstName,
    string? LastName,
    string? PhoneNumber,
    string? Company,
    string? JobTitle,
    ContactCustomFieldsDocument? CustomFields,
    DateTime CreatedAt,
    DateTime? LastModifiedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public ContactCreatedDomainEvent(Contact contact, ContactCustomFieldsDocument? customFields = null)
        : this(
            contact.TenantId,
            contact.Id,
            contact.Email.Value,
            contact.FirstName,
            contact.LastName,
            contact.PhoneNumber,
            contact.Company,
            contact.JobTitle,
            customFields ?? new ContactCustomFieldsDocument(),
            contact.CreatedAt,
            contact.LastModifiedAt,
            DateTime.UtcNow)
    { }

    // For deserialization
    [JsonConstructor]
    public ContactCreatedDomainEvent()
        : this(Guid.Empty, Guid.Empty, string.Empty, null, null, null, null, null, null, default, null, default) { }
}
