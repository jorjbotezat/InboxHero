namespace InboxHero.Shared.Contracts.Segments;

[JsonConverter(typeof(JsonStringEnumConverter<SegmentCriteriaOperation>))]
public enum SegmentCriteriaOperation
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
