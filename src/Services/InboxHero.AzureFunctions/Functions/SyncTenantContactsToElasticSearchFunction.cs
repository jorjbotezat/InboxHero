using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.Core.Bulk;

using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Contacts;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace InboxHero.AzureFunctions.Functions;

public sealed class SyncTenantContactsToElasticSearchFunction(
    ILogger<SyncTenantContactsToElasticSearchFunction> logger,
    CosmosClient cosmosClient,
    ElasticsearchClient elasticsearchClient)
{
    private readonly ILogger<SyncTenantContactsToElasticSearchFunction> _logger = logger;
    private readonly CosmosClient _cosmosClient = cosmosClient;
    private readonly ElasticsearchClient _elasticsearchClient = elasticsearchClient;

    private const int BatchSize = 1_000;

    [Function("SyncTenantContactsToElasticSearchFunction")]
    public async Task<IActionResult> Run([HttpTrigger(AuthorizationLevel.Function, "post")] HttpRequest req)
    {
        var tenantId = req.Query["tenantId"].ToString();
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            return new BadRequestObjectResult("Please provide a tenantId query parameter.");
        }

        if (!Guid.TryParse(tenantId, out var tenantGuid))
        {
            return new BadRequestObjectResult("The tenantId query parameter is not a valid GUID.");
        }

        var container = _cosmosClient.GetContainer(ResourceNames.CosmosDatabase.Contacts, ResourceNames.CosmosContainer.Contacts);



        string? continuationToken = null;

        do
        {
            (continuationToken, var contacts) = await ReadBatchesAsync(container, tenantId, continuationToken);

            await BulkIndexAsync(contacts);

        } while (!string.IsNullOrWhiteSpace(continuationToken));

        return new OkObjectResult(new
        {
            Message = "Contacts synced successfully.",
            TenantId = tenantId,
        });
    }

    private async Task BulkIndexAsync(List<ContactSearchDocument> contacts)
    {
        if (contacts.Count == 0)
        {
            _logger.LogInformation("No contacts to index, skipping bulk operation.");
            return;
        }

        var operations = contacts.Select(c =>
            new BulkIndexOperation<ContactSearchDocument>(c)
            {
                Id = $"{c.TenantId:N}:{c.Id:N}"
            })
            .ToList<IBulkOperation>();

        var bulkResponse = await _elasticsearchClient.BulkAsync(b => b
                       .Index(ResourceNames.ElasticsearchIndex.Contacts)
                       .IndexMany(contacts, (descriptor, doc) =>
                           descriptor.Id(ContactSearchDocument.ComposeEsId(doc.TenantId, doc.Id))));

        if (!bulkResponse.IsValidResponse)
        {
            _logger.LogError("Elasticsearch bulk indexing failed: {DebugInfo}", bulkResponse.DebugInformation);
            throw new Exception("Elastic bulk indexing failed");
        }

    }

    private async Task<(string? continuationToken, List<ContactSearchDocument>)> ReadBatchesAsync(Container container, string tenantId, string? continuationToken)
    {
        var query = new QueryDefinition("SELECT * FROM c WHERE c.tenantId = @tenantId AND c[\"$type\"] = @type")
            .WithParameter("@tenantId", tenantId)
             .WithParameter("@type", "Contact");

        var iterator = container.GetItemQueryIterator<ContactSearchDocument>(
         query,
         continuationToken,
         new QueryRequestOptions
         {
             PartitionKey = new PartitionKey(tenantId),
             MaxItemCount = BatchSize
         });

        if (!iterator.HasMoreResults)
            return (null, []);

        var response = await iterator.ReadNextAsync();

        return (response.ContinuationToken, response.Resource.ToList());
    }
}
