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

    public Task<long> GetContactCountAsync(
        Segment segment,
        CancellationToken cancellationToken = default) =>
        GetContactCountAsync(segment.TenantId, segment.Criteria, cancellationToken);

    public async Task<long> GetContactCountAsync(
        Guid tenantId,
        Criteria criteria,
        CancellationToken cancellationToken = default)
    {
        var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(tenantId);
        var criteriaQuery = elasticQueryFactory.BuildQuery(criteria, tenantId);

        var countResponse = await elasticsearchClient.CountAsync<ContactSearchDocument>(c => c
            .Indices(tenantIndex)
            .Query(criteriaQuery), cancellationToken);

        if (countResponse.ApiCallDetails.HttpStatusCode == 404)
        {
            return 0L;
        }

        if (!countResponse.IsValidResponse)
        {
            throw new InvalidOperationException($"Failed to count contacts for tenant '{tenantId}': {countResponse.DebugInformation}");
        }

        return countResponse.Count;
    }

    public async IAsyncEnumerable<ContactSearchDocument> StreamContactsAsync(
        Segment segment,
        int batchSize = 1000,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(segment.TenantId);
        var criteriaQuery = elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);
        var clampedBatchSize = Math.Clamp(batchSize, 1, 2000);

        var pitId = await TryOpenPointInTimeAsync(tenantIndex, segment.Id, cancellationToken);
        if (pitId is null)
        {
            yield break;
        }

        IReadOnlyCollection<FieldValue>? searchAfterValues = null;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var searchResponse = await SearchPitBatchAsync(
                    pitId, searchAfterValues, clampedBatchSize, criteriaQuery, segment.Id, cancellationToken);

                pitId = searchResponse.PitId ?? pitId;
                if (searchResponse.Hits.Count == 0)
                {
                    break;
                }

                foreach (var source in searchResponse.Hits.Select(hit => hit.Source).OfType<ContactSearchDocument>())
                {
                    yield return source;
                }

                if (searchResponse.Hits.Count < clampedBatchSize)
                {
                    break;
                }

                searchAfterValues = searchResponse.Hits.Last().Sort;
            }
        }
        finally
        {
            await ClosePointInTimeBestEffortAsync(pitId);
        }
    }

    private async Task<string?> TryOpenPointInTimeAsync(
        string tenantIndex,
        Guid segmentId,
        CancellationToken cancellationToken)
    {
        var pitResponse = await elasticsearchClient.OpenPointInTimeAsync(
            new OpenPointInTimeRequest(tenantIndex) { KeepAlive = "2m" },
            cancellationToken);

        if (pitResponse.ApiCallDetails.HttpStatusCode == 404)
        {
            return null;
        }

        if (!pitResponse.IsValidResponse || string.IsNullOrEmpty(pitResponse.Id))
        {
            throw new InvalidOperationException($"Failed to open point in time for segment '{segmentId}': {pitResponse.DebugInformation}");
        }

        return pitResponse.Id;
    }

    private async Task<SearchResponse<ContactSearchDocument>> SearchPitBatchAsync(
        string pitId,
        IReadOnlyCollection<FieldValue>? searchAfterValues,
        int batchSize,
        Elastic.Clients.Elasticsearch.QueryDsl.Query criteriaQuery,
        Guid segmentId,
        CancellationToken cancellationToken)
    {
        var searchResponse = await elasticsearchClient.SearchAsync<ContactSearchDocument>(s =>
        {
            s.Size(batchSize)
             .Pit(pitId, p => p.KeepAlive("2m"))
             .Query(criteriaQuery)
             .Sort(so => so.Field(new Field("_shard_doc"), d => d.Order(SortOrder.Asc)));

            if (searchAfterValues is { Count: > 0 })
            {
                List<FieldValue> searchAfterList = [.. searchAfterValues];
                s.SearchAfter(searchAfterList);
            }
        }, cancellationToken);

        if (!searchResponse.IsValidResponse)
        {
            throw new InvalidOperationException($"Failed to search contacts with PIT for segment '{segmentId}': {searchResponse.DebugInformation}");
        }

        return searchResponse;
    }

    private async Task ClosePointInTimeBestEffortAsync(string? pitId)
    {
        try
        {
            if (!string.IsNullOrEmpty(pitId))
            {
                await elasticsearchClient.ClosePointInTimeAsync(new ClosePointInTimeRequest { Id = pitId }, CancellationToken.None);
            }
        }
        catch
        {
            // Best-effort close
        }
    }
}
