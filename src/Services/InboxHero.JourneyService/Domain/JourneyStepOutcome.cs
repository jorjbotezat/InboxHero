namespace InboxHero.JourneyService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<JourneyStepOutcome>))]
public enum JourneyStepOutcome
{
    Entered = 0,
    EmailQueued = 1,
    EmailSent = 2,
    EmailFailed = 3,
    DelayStarted = 4,
    DelayCompleted = 5,
    ConditionTrue = 6,
    ConditionFalse = 7,
    Exited = 8
}
