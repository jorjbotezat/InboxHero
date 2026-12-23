namespace InboxHero.CampaignService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<CampaignKind>))]
public enum CampaignKind
{
    Broadcast = 0,
    JourneyStep = 1
}
