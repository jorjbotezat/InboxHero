namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class HasNotClickedLinkQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.HasNotClickedLink;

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
                        Path = "clickerIds"
                    })
                }
            ]
        };
    }
}
