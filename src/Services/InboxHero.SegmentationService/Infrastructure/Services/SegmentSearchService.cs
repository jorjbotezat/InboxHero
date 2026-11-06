using System.Runtime.CompilerServices;
using Elastic.Clients.Elasticsearch.Core.Search;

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

    public async IAsyncEnumerable<ContactSearchDocument> StreamContactsAsync(
        Segment segment,
        int batchSize = 1000,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(segment.TenantId);
        var criteriaQuery = elasticQueryFactory.BuildQuery(segment.Criteria, segment.TenantId);
        var clampedBatchSize = Math.Clamp(batchSize, 1, 2000);

        var pitResponse = await elasticsearchClient.OpenPointInTimeAsync(
            new OpenPointInTimeRequest(tenantIndex) { KeepAlive = "2m" },
            cancellationToken);

        if (pitResponse.ApiCallDetails.HttpStatusCode == 404)
        {
            yield break;
        }

        if (!pitResponse.IsValidResponse || string.IsNullOrEmpty(pitResponse.Id))
        {
            throw new InvalidOperationException($"Failed to open point in time for segment '{segment.Id}': {pitResponse.DebugInformation}");
        }

        var pitId = pitResponse.Id;
        IReadOnlyCollection<FieldValue>? searchAfterValues = null;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var currentPitId = pitId;
                var currentSearchAfter = searchAfterValues;

                var searchResponse = await elasticsearchClient.SearchAsync<ContactSearchDocument>(s =>
                {
                    s.Size(clampedBatchSize)
                     .Pit(currentPitId, p => p.KeepAlive("2m"))
                     .Query(criteriaQuery)
                     .Sort(so => so.Field(new Field("_shard_doc"), d => d.Order(SortOrder.Asc)));

                    if (currentSearchAfter != null && currentSearchAfter.Count > 0)
                    {
                        s.SearchAfter(currentSearchAfter.ToArray());
                    }
                }, cancellationToken);

                if (!searchResponse.IsValidResponse)
                {
                    throw new InvalidOperationException($"Failed to search contacts with PIT for segment '{segment.Id}': {searchResponse.DebugInformation}");
                }

                if (searchResponse.PitId != null)
                {
                    pitId = searchResponse.PitId;
                }

                if (searchResponse.Hits.Count == 0)
                {
                    break;
                }

                foreach (var hit in searchResponse.Hits)
                {
                    if (hit.Source is not null)
                    {
                        yield return hit.Source;
                    }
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
}
