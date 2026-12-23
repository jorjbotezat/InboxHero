namespace InboxHero.JourneyService.Serialization;

[JsonSerializable(typeof(JourneyGraphDefinition))]
[JsonSerializable(typeof(JourneyNodeDefinition))]
[JsonSerializable(typeof(JourneyResponse))]
[JsonSerializable(typeof(CreateJourneyRequest))]
[JsonSerializable(typeof(UpdateJourneyDraftRequest))]
[JsonSerializable(typeof(JourneyListItem))]
[JsonSerializable(typeof(PaginatedResult<JourneyListItem>))]
[JsonSerializable(typeof(JourneyHistoryItem))]
[JsonSerializable(typeof(IReadOnlyList<JourneyHistoryItem>))]
[JsonSerializable(typeof(JourneyEnrollmentItem))]
[JsonSerializable(typeof(JourneyStepTimelineItem))]
[JsonSerializable(typeof(PaginatedResult<JourneyEnrollmentItem>))]
[JsonSerializable(typeof(JourneyMetricsSnapshot))]
[JsonSerializable(typeof(JourneyNodeMetricsItem))]
[JsonSerializable(typeof(JourneyStatus))]
[JsonSerializable(typeof(ReEnrollmentPolicy))]
[JsonSerializable(typeof(JourneyTriggerType))]
[JsonSerializable(typeof(JourneyEnrollmentStatus))]
[JsonSerializable(typeof(JourneyExitReason))]
[JsonSerializable(typeof(JourneyNodeType))]
[JsonSerializable(typeof(DelayDurationUnit))]
[JsonSerializable(typeof(JourneyConditionKind))]
[JsonSerializable(typeof(JourneyEngagementOperator))]
[JsonSerializable(typeof(JourneyStepOutcome))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class JourneyServiceJsonContext : JsonSerializerContext;
