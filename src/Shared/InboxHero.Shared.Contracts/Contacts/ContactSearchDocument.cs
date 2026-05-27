namespace InboxHero.Shared.Contracts.Contacts;

public sealed record ContactSearchDocument
{
    public Guid TenantId { get; init; }
    public Guid Id { get; init; }
    public string Email { get; init; } = null!;
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? PhoneNumber { get; init; }
    public string? Company { get; init; }
    public string? JobTitle { get; init; }
    public Dictionary<string, string?> CustomFields { get; init; } = new();
    public DateTime CreatedAt { get; init; }
    public DateTime? LastModifiedAt { get; init; }

    public static string ComposeEsId(Guid tenantId, Guid id) => $"{tenantId:N}:{id:N}";
}
