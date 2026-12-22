namespace InboxHero.JourneyService.Domain.Graph;

public sealed record JourneyNodeDefinition(
    string Id,
    JourneyNodeType Type,
    string? Label = null,
    string? NextNodeId = null,
    JourneyTriggerType? TriggerType = null,
    Guid? SegmentId = null,
    Guid? CampaignId = null,
    bool EnrollExistingContactsOnActivation = false,
    int? DurationValue = null,
    DelayDurationUnit? DurationUnit = null,
    JourneyConditionKind? ConditionKind = null,
    Guid? SourceCampaignId = null,
    JourneyEngagementOperator? EngagementOperator = null,
    Guid? LinkId = null,
    SegmentCriteria? Criteria = null,
    string? TrueNodeId = null,
    string? FalseNodeId = null)
{
    public IEnumerable<string> GetOutgoingTargets()
    {
        if (Type == JourneyNodeType.Condition)
        {
            if (!string.IsNullOrWhiteSpace(TrueNodeId))
            {
                yield return TrueNodeId;
            }

            if (!string.IsNullOrWhiteSpace(FalseNodeId))
            {
                yield return FalseNodeId;
            }

            yield break;
        }

        if (!string.IsNullOrWhiteSpace(NextNodeId))
        {
            yield return NextNodeId;
        }
    }

    public TimeSpan ToDelayTimeSpan() =>
        DurationUnit switch
        {
            DelayDurationUnit.Seconds => TimeSpan.FromSeconds(DurationValue ?? 0),
            DelayDurationUnit.Minutes => TimeSpan.FromMinutes(DurationValue ?? 0),
            DelayDurationUnit.Hours => TimeSpan.FromHours(DurationValue ?? 0),
            DelayDurationUnit.Days => TimeSpan.FromDays(DurationValue ?? 0),
            _ => TimeSpan.Zero
        };
}
