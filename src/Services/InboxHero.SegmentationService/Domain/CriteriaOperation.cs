namespace InboxHero.SegmentationService.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<CriteriaOperation>))]
public enum CriteriaOperation
{
    Equals,
    NotEquals,
    Contains,
    GreaterThan,
    LessThan,
    HasOpenedCampaign,
    HasNotOpenedCampaign,
    HasClickedLink,
    HasNotClickedLink,
    HasClickedSpecificLink,
    HasNotClickedSpecificLink,
    HasFailedCampaignDelivery
}
