namespace InboxHero.JourneyService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<DelayDurationUnit>))]
public enum DelayDurationUnit
{
    Seconds = 0,
    Minutes = 1,
    Hours = 2,
    Days = 3
}
