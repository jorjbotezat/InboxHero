namespace InboxHero.Shared.Contracts.Contacts;

public sealed record CachedContact
{
    public string Id { get; init; } = default!;
    public string TenantId { get; init; } = default!;
    public string Email { get; init; } = default!;
    public string FirstName { get; init; } = default!;
    public string LastName { get; init; } = default!;
    public ContactProcessingStatus Status { get; init; }
}
