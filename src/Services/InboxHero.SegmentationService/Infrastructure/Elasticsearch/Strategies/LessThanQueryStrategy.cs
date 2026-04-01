namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class LessThanQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.LessThan;

    public Query BuildQuery(string field, string value) => 
        new NumberRangeQuery
        {
            Field = new Field(field),
            Lt = double.Parse(value)
        };
}
