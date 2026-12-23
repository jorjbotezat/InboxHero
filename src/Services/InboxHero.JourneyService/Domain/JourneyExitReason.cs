namespace InboxHero.JourneyService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<JourneyExitReason>))]
public enum JourneyExitReason
{
    None = 0,
    Completed = 1,
    ManualExit = 2,
    JourneyStopped = 3,
    ContactDeleted = 4,
    DeliveryFailed = 5
}
