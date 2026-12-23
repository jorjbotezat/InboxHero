namespace InboxHero.Shared.Contracts.Contacts;

public sealed record ContactDeletedDomainEvent(
    Guid TenantId,
    Guid Id,
    string Email,
    string? FirstName,
    string? LastName,
    DateTime CreatedAt,
    DateTime? LastModifiedAt,
    DateTime OccurredOnUtc) : DomainEvent, IRequest
{
    [JsonConstructor]
    public ContactDeletedDomainEvent()
        : this(Guid.Empty, Guid.Empty, string.Empty, null, null, default, null, default)
    {
    }
}
