namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class HasNotOpenedCampaignQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.HasNotOpenedCampaign;

    // `field` is intentionally unused: Terms Lookup always targets the `id` field on the contact index.
    public Query BuildQuery(string field, string value)
    {
        var docId = CampaignEngagementValueParser.TryParseCampaignId(value, out var parsed) ? parsed : value;
        return new BoolQuery
        {
            Must = [CampaignEngagementTermsLookup.Build(docId, "sentIds")],
            MustNot = [CampaignEngagementTermsLookup.Build(docId, "openerIds")]
        };
    }
}
