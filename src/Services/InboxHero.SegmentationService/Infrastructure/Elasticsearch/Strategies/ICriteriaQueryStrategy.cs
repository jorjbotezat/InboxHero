namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

/// <summary>
/// Strategy interface for building Elasticsearch queries based on criteria operations.
/// </summary>
public interface ICriteriaQueryStrategy
{
    CriteriaOperation Operation { get; }
    Query BuildQuery(string field, string value);
}
