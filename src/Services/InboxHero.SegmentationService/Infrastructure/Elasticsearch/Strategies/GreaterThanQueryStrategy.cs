namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class GreaterThanQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.GreaterThan;

    public Query BuildQuery(string field, string value) => 
        new NumberRangeQuery
        {
            Field = new Field(field),
            Gt = new(double.Parse(value))
        };
}
