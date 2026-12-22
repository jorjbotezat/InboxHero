namespace InboxHero.Shared.Contracts.Serialization;

/// <summary>
/// Source-generated JSON context for shared contract types serialized across services.
/// </summary>
[JsonSerializable(typeof(OutboxEnvelope))]
[JsonSerializable(typeof(AnalyticsEventIngested))]
[JsonSerializable(typeof(AnalyticsEventType))]
[JsonSerializable(typeof(CampaignCompletedDomainEvent))]
[JsonSerializable(typeof(ContactCreatedDomainEvent))]
[JsonSerializable(typeof(ContactUpdatedDomainEvent))]
[JsonSerializable(typeof(ContactDeletedDomainEvent))]
[JsonSerializable(typeof(ContactSearchDocument))]
[JsonSerializable(typeof(ContactCustomFieldsDocument))]
[JsonSerializable(typeof(ContactFieldType))]
[JsonSerializable(typeof(EmailSentEvent))]
[JsonSerializable(typeof(EmailFailedEvent))]
[JsonSerializable(typeof(JourneyEmailBatchQueuedEvent))]
[JsonSerializable(typeof(JourneyBatchEmailsCompletedEvent))]
[JsonSerializable(typeof(JourneyBatchContactItem))]
[JsonSerializable(typeof(SegmentCriteria))]
[JsonSerializable(typeof(SegmentCriteriaOperation))]
[JsonSerializable(typeof(SegmentLogicalOperation))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class SharedContractsJsonContext : JsonSerializerContext;
