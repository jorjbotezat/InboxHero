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
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: Failed to ensure Elasticsearch index '{indexName}': {ex.Message}");
        }
    }

    public static async Task EnsureIndexTemplateExistsAsync(
        this ElasticsearchClient esClient,
        string templateName,
        Action<PutIndexTemplateRequestDescriptor> selector,
        CancellationToken cancellationToken)
    {
        try
        {
            var putResponse = await esClient.Indices.PutIndexTemplateAsync(
                templateName,
                selector,
                cancellationToken);

            if (!putResponse.IsValidResponse)
            {
                throw new BadRequestException($"Failed to put Elasticsearch index template '{templateName}': {putResponse.DebugInformation}");
            }
        }
        catch (BadRequestException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: Failed to ensure Elasticsearch index template '{templateName}': {ex.Message}");
        }
    }
}
