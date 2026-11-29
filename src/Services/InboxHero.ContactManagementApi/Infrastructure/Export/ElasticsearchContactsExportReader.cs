using System.Runtime.CompilerServices;

using Elastic.Clients.Elasticsearch.Core.Search;

namespace InboxHero.ContactManagementApi.Infrastructure.Export;

/// <summary>
/// Streams all contacts for a tenant from Elasticsearch using Point-in-Time (PIT) and <c>search_after</c>.
/// </summary>
public sealed class ElasticsearchContactsExportReader(
    ElasticsearchClient elasticsearchClient,
    ILogger<ElasticsearchContactsExportReader> logger) : IContactsExportReader
{
    private const string PitKeepAlive = "2m";
    private const int MaxBatchSize = 2000;

    public async Task<long?> CountContactsAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(tenantId);
        var countResponse = await elasticsearchClient.CountAsync<ContactSearchDocument>(
            c => c.Indices(tenantIndex),
            cancellationToken);

        if (countResponse.ApiCallDetails.HttpStatusCode == StatusCodes.Status404NotFound)
        {
            return 0;
        }

        if (!countResponse.IsValidResponse)
        {
            logger.LogWarning(
                "Elasticsearch count failed for tenant {TenantId} index {Index}: {DebugInfo}",
                tenantId,
                tenantIndex,
                countResponse.DebugInformation);
            return null;
        }

        return countResponse.Count;
    }

    public async IAsyncEnumerable<IReadOnlyList<ContactSearchDocument>> StreamContactBatchesAsync(
        Guid tenantId,
        int batchSize = 1000,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(tenantId);
        var clampedBatchSize = Math.Clamp(batchSize, 1, MaxBatchSize);

        var pitId = await TryOpenPointInTimeAsync(tenantIndex, tenantId, cancellationToken);
        if (pitId is null)
        {
            yield break;
        }

        IReadOnlyCollection<FieldValue>? searchAfterValues = null;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var response = await SearchPitBatchAsync(
                    pitId,
                    searchAfterValues,
                    clampedBatchSize,
                    tenantId,
                    cancellationToken);

                pitId = response.PitId ?? pitId;
                if (response.Hits.Count == 0)
                {
                    break;
                }

                var batch = response.Hits
                    .Select(hit => hit.Source)
                    .OfType<ContactSearchDocument>()
                    .ToList();

                if (batch.Count > 0)
                {
                    yield return batch;
                }

                if (response.Hits.Count < clampedBatchSize)
                {
                    break;
                }

                searchAfterValues = response.Hits.Last().Sort;
            }
        }
        finally
        {
            await ClosePointInTimeBestEffortAsync(pitId);
        }
    }

    private async Task<string?> TryOpenPointInTimeAsync(
        string tenantIndex,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var pitResponse = await elasticsearchClient.OpenPointInTimeAsync(
            new OpenPointInTimeRequest(tenantIndex) { KeepAlive = PitKeepAlive },
            cancellationToken);

        if (pitResponse.ApiCallDetails.HttpStatusCode == StatusCodes.Status404NotFound)
        {
            return null;
        }

        if (!pitResponse.IsValidResponse || string.IsNullOrEmpty(pitResponse.Id))
        {
            throw new InvalidOperationException(
                $"Failed to open Elasticsearch PIT for tenant '{tenantId}': {pitResponse.DebugInformation}");
        }

        return pitResponse.Id;
    }

    private async Task<SearchResponse<ContactSearchDocument>> SearchPitBatchAsync(
        string pitId,
        IReadOnlyCollection<FieldValue>? searchAfterValues,
        int batchSize,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var response = await elasticsearchClient.SearchAsync<ContactSearchDocument>(s =>
        {
            s.Size(batchSize)
             .Pit(pitId, p => p.KeepAlive(PitKeepAlive))
             .Sort(so => so.Field(new Field("_shard_doc"), d => d.Order(SortOrder.Asc)));

            if (searchAfterValues is { Count: > 0 })
            {
                List<FieldValue> searchAfter = [.. searchAfterValues];
                s.SearchAfter(searchAfter);
            }
        }, cancellationToken);

        if (!response.IsValidResponse)
        {
            throw new InvalidOperationException(
                $"Failed to search contacts with PIT for tenant '{tenantId}': {response.DebugInformation}");
        }

        return response;
    }

    private async Task ClosePointInTimeBestEffortAsync(string? pitId)
    {
        if (string.IsNullOrEmpty(pitId))
        {
            return;
        }

        try
        {
            await elasticsearchClient.ClosePointInTimeAsync(
                new ClosePointInTimeRequest { Id = pitId },
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Best-effort close of Elasticsearch PIT {PitId} failed.", pitId);
        }
    }
}
