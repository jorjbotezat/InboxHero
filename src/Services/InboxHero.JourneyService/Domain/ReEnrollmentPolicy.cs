namespace InboxHero.JourneyService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<ReEnrollmentPolicy>))]
public enum ReEnrollmentPolicy
{
    OnceEver = 0,
    AllowAfterCompletion = 1
}
