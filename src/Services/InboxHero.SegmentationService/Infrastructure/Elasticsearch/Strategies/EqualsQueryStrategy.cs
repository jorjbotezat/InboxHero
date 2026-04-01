namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class EqualsQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.Equals;

    public Query BuildQuery(string field, string value) => 
        new TermQuery
        {
            Field = field + ".keyword",
            Value = value
        };
}
