namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class HasClickedSpecificLinkQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.HasClickedSpecificLink;

    // `field` is intentionally unused: Terms Lookup always targets the `id` field on the contact index.
    public Query BuildQuery(string field, string value)
    {
        var docId = CampaignEngagementValueParser.TryParseLinkInCampaign(value, out _, out var linkLookupDocId)
            ? linkLookupDocId
            : value;
        return CampaignEngagementTermsLookup.Build(docId, "clickerIds");
    }
}
