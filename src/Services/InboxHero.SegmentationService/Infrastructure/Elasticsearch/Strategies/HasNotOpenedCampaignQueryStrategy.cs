namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class HasNotOpenedCampaignQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.HasNotOpenedCampaign;

    // `field` is intentionally unused: Terms Lookup always targets the `id` field on the contact index.
    // `value` is the campaign ID used as the lookup document ID in the `campaign-engagements` index.
    public Query BuildQuery(string field, string value)
    {
        return new BoolQuery
        {
            MustNot = [
                new TermsQuery
                {
                    Field = "id",
                    Terms = new TermsQueryField(new TermsLookup
                    {
                        Index = ResourceNames.ElasticsearchIndex.CampaignEngagements,
                        Id = value,
                        Path = "openerIds"
                    })
                }
            ]
        };
    }
}
