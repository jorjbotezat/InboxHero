using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.QueryDsl;

namespace SegmentationService.Infrastructure;

public static class ElasticQueryFactory
{
    public static Query BuildQuery(Criteria criteria, Guid TenantId)
    {
        var segmentCriteria = BuildSegmentQuery(criteria);
        
        // TenantId is mapped as Keyword type, so no .keyword suffix needed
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

    private static Query BuildSegmentQuery(Criteria criteria)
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

    private static Query BuildLeaf(Criteria criteria)
    {
        // Leaf query
        if (criteria.Field is null || criteria.Operation is null || criteria.Value is null)
            throw new InboxHero.Shared.Exceptions.ValidationException("Criteria", "Invalid criteria: Field, Operation, and Value are required for leaf criteria");

        return criteria.Operation switch
        {
            CriteriaOperation.Equals =>
                new TermQuery
                {
                    Field = criteria.Field + ".keyword",
                    Value = criteria.Value
                },

            CriteriaOperation.NotEquals =>
                new BoolQuery
                {
                    MustNot =
                    [
                        new TermQuery
                        {
                            Field = criteria.Field,
                            Value = criteria.Value
                        }
                    ]
                },

            CriteriaOperation.Contains =>
                new WildcardQuery
                {
                    Field = new Field(criteria.Field + ".keyword"),
                    Value = $"*{criteria.Value}*",
                    CaseInsensitive = true  // Make wildcard search case-insensitive
                },

            CriteriaOperation.GreaterThan =>
                new NumberRangeQuery
                {
                    Field = new Field(criteria.Field),
                    Gt = new(double.Parse(criteria.Value))
                },

            CriteriaOperation.LessThan =>
                new NumberRangeQuery
                {
                    Field = new Field(criteria.Field),
                    Lt = double.Parse(criteria.Value)
                },

            _ => throw new InboxHero.Shared.Exceptions.BadRequestException($"Unsupported criteria operation: {criteria.Operation}")
        };
    }
}
