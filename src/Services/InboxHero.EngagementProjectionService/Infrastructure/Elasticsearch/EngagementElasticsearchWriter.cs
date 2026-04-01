using Elastic.Clients.Elasticsearch;
using Microsoft.Extensions.Logging;

namespace InboxHero.EngagementProjectionService.Infrastructure.Elasticsearch;

public sealed class EngagementElasticsearchWriter(
    ElasticsearchClient esClient,
    ILogger<EngagementElasticsearchWriter> logger) : IEngagementElasticsearchWriter
{
    public async Task UpdateAsync(IndexName index, Id docId, Action<UpdateRequestDescriptor<object, object>> configure, CancellationToken ct)
    {
        var response = await esClient.UpdateAsync(index, docId, configure, ct);
        if (!response.IsValidResponse)
        {
            logger.LogError("ES update failed for {Index}/{DocId}: {Error}", index, docId, response.DebugInformation);
            throw new InvalidOperationException($"Elasticsearch update failed for {index}/{docId}: {response.DebugInformation}");
        }
    }

    public async Task IndexAsync(object document, Action<IndexRequestDescriptor<object>> configure, CancellationToken ct)
    {
        var response = await esClient.IndexAsync(document, configure, ct);
        if (!response.IsValidResponse)
        {
            logger.LogError("ES index failed: {Error}", response.DebugInformation);
            throw new InvalidOperationException($"Elasticsearch index failed: {response.DebugInformation}");
        }
    }
}
