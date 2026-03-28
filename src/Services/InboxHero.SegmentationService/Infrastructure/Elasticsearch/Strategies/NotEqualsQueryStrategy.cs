namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class NotEqualsQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.NotEquals;

    public Query BuildQuery(string field, string value) => 
        new BoolQuery
        {
            MustNot =
                [
                    new TermQuery
                    {
                        Field = field,
                        Value = value
                    }
                ]
        };
}
