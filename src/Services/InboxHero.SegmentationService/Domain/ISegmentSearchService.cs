namespace InboxHero.SegmentationService.Domain;

/// <summary>
/// Domain service for searching contacts within segments using Elasticsearch.
/// Coordinates between Segment domain entities and Elasticsearch contact index.
/// </summary>
public interface ISegmentSearchService
{
    /// <summary>
    /// Gets all contacts matching the segment criteria.
    /// </summary>
    Task<IReadOnlyCollection<ContactSearchDocument>> GetContactsAsync(
        Segment segment,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets paginated contacts matching the segment criteria.
    /// </summary>
    Task<PaginatedResult<ContactSearchDocument>> GetContactsAsync(
        Segment segment,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the total count of contacts matching the segment criteria.
    /// </summary>
    Task<long> GetContactCountAsync(
        Segment segment,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the total count of contacts matching ad-hoc criteria for a tenant without persisting a segment.
    /// </summary>
    Task<long> GetContactCountAsync(
        Guid tenantId,
        Criteria criteria,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Streams contacts matching the segment criteria using Point-in-Time and search_after pagination.
    /// </summary>
    IAsyncEnumerable<ContactSearchDocument> StreamContactsAsync(
        Segment segment,
        int batchSize = 1000,
        CancellationToken cancellationToken = default);
}
