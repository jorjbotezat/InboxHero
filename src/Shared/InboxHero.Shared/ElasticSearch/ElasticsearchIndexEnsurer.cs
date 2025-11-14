using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.IndexManagement;

using InboxHero.Shared.Exceptions;

namespace InboxHero.Shared.ElasticSearch;

public static class ElasticsearchIndexEnsurer
{
    public static async Task EnsureIndexExistsAsync(
        this ElasticsearchClient esClient,
        string indexName,
        Action<CreateIndexRequestDescriptor> selector,
        CancellationToken cancellationToken)
    {
        try
        {
            var exists = await esClient.Indices.ExistsAsync(indexName, cancellationToken);
            if (exists.Exists)
            {
                return;
            }

            var createResponse = await esClient.Indices.CreateAsync(indexName,
                selector,
                cancellationToken);

            if (!createResponse.IsValidResponse)
            {
                throw new BadRequestException($"Failed to create Elasticsearch index '{indexName}': {createResponse.DebugInformation}");
            }
        }
        catch (BadRequestException)
        {
            // Re-throw our custom exceptions
            throw;
        }
        catch (Exception ex)
        {
            // Log and swallow other exceptions during index creation (non-critical)
            // In production, you might want to use ILogger here
            Console.WriteLine($"Warning: Failed to ensure Elasticsearch index '{indexName}': {ex.Message}");
        }
    }
}
