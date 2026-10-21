namespace InboxHero.SegmentationService.Infrastructure.Services;

/// <summary>
/// Domain service that coordinates Elasticsearch contact searches based on segment criteria.
/// Handles the translation of segment criteria into Elasticsearch queries and execution.
/// </summary>
public sealed class SegmentSearchService(
    ElasticsearchClient elasticsearchClient,
    ElasticQueryFactory elasticQueryFactory) : ISegmentSearchService
{
    public async Task<IReadOnlyCollection<ContactSearchDocument>> GetContactsAsync(
        Segment segment,
        CancellationToken cancellationToken = default)
    {
        var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(segment.TenantId);
        var criteriaQuery = elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);

        var response = await elasticsearchClient.SearchAsync<ContactSearchDocument>(s => s
            .Indices(tenantIndex)
            .Query(criteriaQuery), cancellationToken);

        if (response.ApiCallDetails.HttpStatusCode == 404)
        {
            return [];
        }

        if (!response.IsValidResponse)
        {
            throw new InvalidOperationException($"Failed to search contacts for segment '{segment.Id}': {response.DebugInformation}");
        }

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

        var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(segment.TenantId);
        var criteriaQuery = elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);
        var from = (page - 1) * pageSize;

        var response = await elasticsearchClient.SearchAsync<ContactSearchDocument>(s => s
            .Indices(tenantIndex)
            .From(from)
            .Size(pageSize)
            .TrackTotalHits(true)
            .Query(criteriaQuery),
            cancellationToken);

        if (response.ApiCallDetails.HttpStatusCode == 404)
        {
            return PaginatedResult<ContactSearchDocument>.Empty(page, pageSize);
        }

        if (!response.IsValidResponse)
        {
            throw new InvalidOperationException($"Failed to search paginated contacts for segment '{segment.Id}': {response.DebugInformation}");
        }

        var total = response.HitsMetadata?.Total?.Value1?.Value ?? 0;
        return PaginatedResult<ContactSearchDocument>.Create(response.Documents, page, pageSize, total);
    }

    public async Task<long> GetContactCountAsync(
        Segment segment,
        CancellationToken cancellationToken = default)
    {
        var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(segment.TenantId);
        var criteriaQuery = elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);

        var countResponse = await elasticsearchClient.CountAsync<ContactSearchDocument>(c => c
            .Indices(tenantIndex)
            .Query(criteriaQuery), cancellationToken);

        if (countResponse.ApiCallDetails.HttpStatusCode == 404)
        {
            return 0L;
        }

        if (!countResponse.IsValidResponse)
        {
            throw new InvalidOperationException($"Failed to count contacts for segment '{segment.Id}': {countResponse.DebugInformation}");
        }

        return countResponse.Count;
    }
}
