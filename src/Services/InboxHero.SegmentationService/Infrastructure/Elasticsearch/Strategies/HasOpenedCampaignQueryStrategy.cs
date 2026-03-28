namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class HasOpenedCampaignQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.HasOpenedCampaign;

    public Query BuildQuery(string field, string value)
    {
        return new TermsQuery
        {
            Field = "id",
            Terms = new TermsQueryField(new TermsLookup
            {
                Index = ResourceNames.ElasticsearchIndex.CampaignEngagements,
                Id = value,
                Path = "openerIds"
            })
        };
    }
}
