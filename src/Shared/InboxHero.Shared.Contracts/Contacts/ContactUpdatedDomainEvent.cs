namespace InboxHero.Shared.Contracts.Contacts;

public sealed record ContactUpdatedDomainEvent(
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
    DateTime OccurredOnUtc) : DomainEvent, IRequest
{
    [JsonConstructor]
    public ContactUpdatedDomainEvent()
        : this(Guid.Empty, Guid.Empty, string.Empty, null, null, null, null, null, null, default, null, default)
    {
    }
}
