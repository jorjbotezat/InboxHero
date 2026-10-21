using System.Text.Json.Serialization;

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
    public ContactCustomFieldsDocument CustomFields { get; init; } = new();
    public DateTime CreatedAt { get; init; }
    public DateTime? LastModifiedAt { get; init; }

    public static string ComposeEsId(Guid tenantId, Guid id) => $"{tenantId:N}:{id:N}";
}

public sealed record ContactCustomFieldsDocument
{
    [JsonPropertyName("string")]
    public Dictionary<string, string> Strings { get; init; } = new();

    [JsonPropertyName("number")]
    public Dictionary<string, double> Numbers { get; init; } = new();

    [JsonPropertyName("date")]
    public Dictionary<string, DateTimeOffset> Dates { get; init; } = new();

    [JsonPropertyName("boolean")]
    public Dictionary<string, bool> Booleans { get; init; } = new();
}
