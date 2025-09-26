namespace InboxHero.ContactManagementApi.Events;

public sealed record ContactUpdatedDomainEvent(
    Guid TenantId,
    Guid Id,
    string Email,
    string? FirstName,
    string? LastName,
    DateTime CreatedAt,
    DateTime? LastModifiedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public ContactUpdatedDomainEvent(Contact contact)
        : this(
            contact.TenantId,
            contact.Id,
            contact.Email.Value,
            contact.FirstName,
            contact.LastName,
            contact.CreatedAt,
            contact.LastModifiedAt,
            DateTime.UtcNow)
    { }

    // For deserialization
    [JsonConstructor]
    public ContactUpdatedDomainEvent() : this(default, default, string.Empty, null, null, default, null, default) { }
}
