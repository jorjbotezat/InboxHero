namespace InboxHero.Shared.Contracts.Contacts;

public sealed class CachedContact
{
    public string Id { get; set; } = default!;
    public string TenantId { get; set; } = default!;
    public string Email { get; set; } = default!;
    public string FirstName { get; set; } = default!;
    public string LastName { get; set; } = default!;
    public ContactProcessingStatus Status { get; set; }
}
