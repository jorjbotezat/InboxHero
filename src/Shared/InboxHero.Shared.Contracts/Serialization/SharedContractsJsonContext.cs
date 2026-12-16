namespace InboxHero.Shared.Contracts.Serialization;

/// <summary>
/// Source-generated JSON context for shared contract types serialized across services.
/// </summary>
[JsonSerializable(typeof(OutboxEnvelope))]
[JsonSerializable(typeof(AnalyticsEventIngested))]
[JsonSerializable(typeof(AnalyticsEventType))]
[JsonSerializable(typeof(ContactSearchDocument))]
[JsonSerializable(typeof(ContactCustomFieldsDocument))]
[JsonSerializable(typeof(ContactFieldType))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class SharedContractsJsonContext : JsonSerializerContext;
