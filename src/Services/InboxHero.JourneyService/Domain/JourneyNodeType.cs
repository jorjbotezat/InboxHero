namespace InboxHero.JourneyService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<JourneyNodeType>))]
public enum JourneyNodeType
{
    Trigger = 0,
    SendEmail = 1,
    Delay = 2,
    Condition = 3
}
