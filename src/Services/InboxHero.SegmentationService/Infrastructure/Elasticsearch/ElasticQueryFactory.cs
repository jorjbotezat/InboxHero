namespace InboxHero.SegmentationService.Infrastructure;

public sealed class ElasticQueryFactory(CriteriaQueryStrategyResolver strategyResolver)
{
    private readonly CriteriaQueryStrategyResolver _strategyResolver = strategyResolver;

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

    public Query BuildQuery(Criteria criteria, Guid tenantId, Guid contactId)
    {
        var segmentQuery = BuildQuery(criteria, tenantId);

        var contactFilter = new TermQuery
        {
            Field = "_id",
            Value = FieldValue.FromValue(ContactSearchDocument.ComposeEsId(tenantId, contactId))
        };

        return new BoolQuery
        {
            Must = [segmentQuery, contactFilter]
        };
    }

    private Query BuildSegmentQuery(Criteria criteria)
    {
        if (criteria.IsLeaf)
        {
            return BuildLeaf(criteria);
        }

        // Nested group (AND / OR)
        var queries = criteria.SubCriteria!
            .Select(BuildSegmentQuery)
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
        {
            throw new Shared.Exceptions.ValidationException("Criteria", "Invalid criteria: Field, Operation, and Value are required for leaf criteria");
        }

        var strategy = _strategyResolver.GetStrategy(criteria.Operation.Value);
        return strategy.BuildQuery(criteria.Field, criteria.Value);
    }
}
