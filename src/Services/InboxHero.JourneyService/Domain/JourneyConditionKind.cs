namespace InboxHero.JourneyService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<JourneyConditionKind>))]
public enum JourneyConditionKind
{
    Engagement = 0,
    SegmentOrAttribute = 1
}
