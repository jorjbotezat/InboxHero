namespace InboxHero.JourneyService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<JourneyEnrollmentStatus>))]
public enum JourneyEnrollmentStatus
{
    Active = 0,
    AwaitingEmailDispatch = 1,
    Waiting = 2,
    Processing = 3,
    Completed = 4,
    Exited = 5,
    Failed = 6
}
