namespace InboxHero.JourneyService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<JourneyTriggerType>))]
public enum JourneyTriggerType
{
    SegmentMatched = 0,
    CampaignCompleted = 1,
    ContactCreated = 2
}
