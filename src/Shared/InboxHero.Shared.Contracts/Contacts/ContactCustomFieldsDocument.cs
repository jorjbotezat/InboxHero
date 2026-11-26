using System.Text.Json.Serialization;

namespace InboxHero.Shared.Contracts.Contacts;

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
