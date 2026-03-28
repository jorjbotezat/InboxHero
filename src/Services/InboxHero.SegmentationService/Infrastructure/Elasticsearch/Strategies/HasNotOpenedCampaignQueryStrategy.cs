namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class HasNotOpenedCampaignQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.HasNotOpenedCampaign;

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
