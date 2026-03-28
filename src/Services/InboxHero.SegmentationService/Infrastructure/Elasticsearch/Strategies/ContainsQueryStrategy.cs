namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class ContainsQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.Contains;

    public Query BuildQuery(string field, string value) => 
        new WildcardQuery
        {
            Field = new Field(field + ".keyword"),
            Value = $"*{value}*",
            CaseInsensitive = true
        };
}
