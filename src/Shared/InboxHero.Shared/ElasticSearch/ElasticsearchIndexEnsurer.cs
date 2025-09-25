using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.IndexManagement;

namespace InboxHero.Shared.ElasticSearch;
public static class ElasticsearchIndexEnsurer
{
    public static async Task EnsureIndexExistsAsync(this ElasticsearchClient esClient, string indexName, Action<CreateIndexRequestDescriptor> selector, CancellationToken cancellationToken)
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
                throw new Exception(createResponse.DebugInformation);
            }

        }
        catch (Exception)
        {
        }
    }

}
