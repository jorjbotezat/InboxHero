namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

/// <summary>
/// Resolves the appropriate query strategy based on the criteria operation.
/// </summary>
public sealed class CriteriaQueryStrategyResolver(IEnumerable<ICriteriaQueryStrategy> strategies)
{
    private readonly Dictionary<CriteriaOperation, ICriteriaQueryStrategy> _strategies = strategies.ToDictionary(s => s.Operation);

    public ICriteriaQueryStrategy GetStrategy(CriteriaOperation operation)
    {
        if (_strategies.TryGetValue(operation, out var strategy))
        {
            return strategy;
        }

        throw new BadRequestException($"Unsupported criteria operation: {operation}");
    }
}
