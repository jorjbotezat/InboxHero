namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class HasNotClickedSpecificLinkQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.HasNotClickedSpecificLink;

    // `field` is intentionally unused: Terms Lookup always targets the `id` field on the contact index.
    public Query BuildQuery(string field, string value)
    {
        var parsed = CampaignEngagementValueParser.TryParseLinkInCampaign(value, out var campaignDocId, out var linkLookupDocId);
        var sentDocId = parsed ? campaignDocId : value;
        var clickDocId = parsed ? linkLookupDocId : value;

        return new BoolQuery
        {
            Must = [CampaignEngagementTermsLookup.Build(sentDocId, "sentIds")],
            MustNot = [CampaignEngagementTermsLookup.Build(clickDocId, "clickerIds")]
        };
    }
}
