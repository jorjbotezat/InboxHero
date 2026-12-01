namespace InboxHero.Shared.Contracts.Contacts;

public sealed record ContactCustomFieldsDocument
{
    [JsonPropertyName("string")]
    public Dictionary<string, string> Strings { get; init; } = [];

    [JsonPropertyName("number")]
    public Dictionary<string, double> Numbers { get; init; } = [];

    [JsonPropertyName("date")]
    public Dictionary<string, DateTimeOffset> Dates { get; init; } = [];

    [JsonPropertyName("boolean")]
    public Dictionary<string, bool> Booleans { get; init; } = [];
}
