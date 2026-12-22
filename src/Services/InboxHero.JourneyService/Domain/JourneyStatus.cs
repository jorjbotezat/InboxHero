namespace InboxHero.JourneyService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<JourneyStatus>))]
public enum JourneyStatus
{
    Draft = 0,
    Active = 1,
    Paused = 2,
    Stopped = 3
}
