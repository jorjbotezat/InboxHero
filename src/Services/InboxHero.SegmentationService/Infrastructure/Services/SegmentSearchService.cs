namespace InboxHero.SegmentationService.Infrastructure.Services;

/// <summary>
/// Domain service that coordinates Elasticsearch contact searches based on segment criteria.
/// Handles the translation of segment criteria into Elasticsearch queries and execution.
/// </summary>
public sealed class SegmentSearchService(
    ElasticsearchClient elasticsearchClient,
    ElasticQueryFactory elasticQueryFactory) : ISegmentSearchService
{
    private const string ContactsIndexName = ResourceNames.ElasticsearchIndex.Contacts;

    public async Task<IReadOnlyCollection<ContactSearchDocument>> GetContactsAsync(
        Segment segment,
        CancellationToken cancellationToken = default)
    {
        var criteriaQuery = elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);

        var response = await elasticsearchClient.SearchAsync<ContactSearchDocument>(s => s
            .Indices(ContactsIndexName)
            .Query(criteriaQuery), cancellationToken);

        return response.Documents;
    }

    public async Task<PaginatedResult<ContactSearchDocument>> GetContactsAsync(
        Segment segment,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        // Validate and normalize pagination parameters
        if (page < 1)
        {
            page = 1;
        }

        if (pageSize < 1)
        {
            pageSize = 10;
        }

        if (pageSize > 100)
        {
            pageSize = 100;
        }

        var criteriaQuery = elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);
        var from = (page - 1) * pageSize;

        var response = await elasticsearchClient.SearchAsync<ContactSearchDocument>(s => s
            .Indices(ContactsIndexName)
            .From(from)
            .Size(pageSize)
            .TrackTotalHits(true)
            .Query(criteriaQuery),
            cancellationToken);

        var total = response.HitsMetadata?.Total?.Value1?.Value ?? 0;
        return PaginatedResult<ContactSearchDocument>.Create(response.Documents, page, pageSize, total);
    }

    public async Task<long> GetContactCountAsync(
        Segment segment,
        CancellationToken cancellationToken = default)
    {
        var criteriaQuery = elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);

        var countResponse = await elasticsearchClient.CountAsync<ContactSearchDocument>(c => c
            .Indices(ContactsIndexName)
            .Query(criteriaQuery), cancellationToken);

        return countResponse.Count;
    }

    public async Task<bool> MatchesContactAsync(
        Segment segment,
        Guid contactId,
        CancellationToken cancellationToken = default)
    {
        var criteriaQuery = elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId, contactId);

        var countResponse = await elasticsearchClient.CountAsync<ContactSearchDocument>(c => c
            .Indices(ContactsIndexName)
            .Query(criteriaQuery), cancellationToken);

        return countResponse.Count > 0;
    }
}
