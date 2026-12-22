namespace InboxHero.JourneyService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<JourneyEngagementOperator>))]
public enum JourneyEngagementOperator
{
    HasOpened = 0,
    HasClickedAnyLink = 1,
    HasClickedSpecificLink = 2
}
