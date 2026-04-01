namespace InboxHero.SegmentationService.Infrastructure;

public sealed class ElasticQueryFactory
{
    private readonly CriteriaQueryStrategyResolver _strategyResolver;

    public ElasticQueryFactory(CriteriaQueryStrategyResolver strategyResolver) =>
        _strategyResolver = strategyResolver;

    public Query BuildQuery(Criteria criteria, Guid TenantId)
    {
        var segmentCriteria = BuildSegmentQuery(criteria);

        var tenantFilter = new TermQuery
        {
            Field = "tenantId",
            Value = FieldValue.FromValue(TenantId.ToString())
        };

        Query finalQuery = new BoolQuery
        {
            Must = [tenantFilter, segmentCriteria]
        };

        return finalQuery;
    }

    private Query BuildSegmentQuery(Criteria criteria)
    {
        if (criteria.IsLeaf)
        {
            return BuildLeaf(criteria);
        }

        // Nested group (AND / OR)
        var queries = criteria.SubCriteria!
            .Select(sc => BuildSegmentQuery(sc))
            .ToList();

        return criteria.SegmentOperation switch
        {
            SegmentOperation.And => new BoolQuery { Must = queries },
            SegmentOperation.Or => new BoolQuery { Should = queries, MinimumShouldMatch = 1 },
            _ => throw new BadRequestException($"Unsupported segment operation: {criteria.SegmentOperation}")
        };
    }

    private Query BuildLeaf(Criteria criteria)
    {
        if (criteria.Field is null || criteria.Operation is null || criteria.Value is null)
            throw new InboxHero.Shared.Exceptions.ValidationException("Criteria", "Invalid criteria: Field, Operation, and Value are required for leaf criteria");

        var strategy = _strategyResolver.GetStrategy(criteria.Operation.Value);
        return strategy.BuildQuery(criteria.Field, criteria.Value);
    }
}
