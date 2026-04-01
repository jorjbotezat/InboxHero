using Grpc.Core;
using Elastic.Clients.Elasticsearch;
using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.ContactManagementApi.Grpc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.DurableTask;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Logging;
using Google.Protobuf;

namespace InboxHero.AzureFunctions.Maintenance;

public sealed class SyncContactsDurable(
    ContactExport.ContactExportClient contactClient,
    ElasticsearchClient elasticsearchClient)
{
    [Function(nameof(SyncContactsHttpStarter))]
    public async Task<HttpResponseData> SyncContactsHttpStarter(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "maintenance/sync-contacts")] HttpRequestData req,
        [DurableClient] DurableTaskClient client,
        FunctionContext executionContext)
    {
        var logger = executionContext.GetLogger(nameof(SyncContactsHttpStarter));
        var tenantId = req.Query["tenantId"];

        if (!string.IsNullOrWhiteSpace(tenantId) && !Guid.TryParse(tenantId, out _))
        {
            var badRequest = req.CreateResponse(System.Net.HttpStatusCode.BadRequest);
            await badRequest.WriteStringAsync("Invalid tenantId: must be a valid GUID.");
            return badRequest;
        }

        string instanceId = await client.ScheduleNewOrchestrationInstanceAsync(nameof(SyncContactsOrchestrator), tenantId);
        logger.LogInformation("Started contact sync orchestration with ID = '{instanceId}'.", instanceId);

        return await client.CreateCheckStatusResponseAsync(req, instanceId);
    }

    [Function(nameof(SyncContactsOrchestrator))]
    public async Task<string> SyncContactsOrchestrator(
        [OrchestrationTrigger] TaskOrchestrationContext context)
    {
        var requestedTenantId = context.GetInput<string>();
        var logger = context.CreateReplaySafeLogger(nameof(SyncContactsOrchestrator));

        var tenantsToSync = new List<string>();

        if (!string.IsNullOrWhiteSpace(requestedTenantId))
        {
            tenantsToSync.Add(requestedTenantId);
        }
        else
        {
            logger.LogInformation("No tenantId provided. Fetching all tenants via gRPC...");
            var allTenants = await context.CallActivityAsync<List<string>>(nameof(GetAllContactTenantsGrpcActivity));
            tenantsToSync.AddRange(allTenants);
        }

        // Fan-out: Sync each tenant in parallel
        var tasks = tenantsToSync.Select(tenantId => 
            context.CallActivityAsync<int>(nameof(SyncSingleTenantContactsGrpcActivity), tenantId)).ToList();

        await Task.WhenAll(tasks);

        var totalSynced = tasks.Sum(t => t.Result);
        return $"Successfully synced {totalSynced} contacts across {tenantsToSync.Count} tenants via gRPC.";
    }

    [Function(nameof(GetAllContactTenantsGrpcActivity))]
    public async Task<List<string>> GetAllContactTenantsGrpcActivity(
        [ActivityTrigger] object? input,
        FunctionContext executionContext)
    {
        var response = await contactClient.GetTenantsAsync(new GetTenantsRequest());
        return response.TenantIds.Select(id => new Guid(id.ToByteArray()).ToString()).ToList();
    }

    [Function(nameof(SyncSingleTenantContactsGrpcActivity))]
    public async Task<int> SyncSingleTenantContactsGrpcActivity(
        [ActivityTrigger] string tenantId,
        FunctionContext executionContext)
    {
        var logger = executionContext.GetLogger(nameof(SyncSingleTenantContactsGrpcActivity));
        var contacts = new List<ContactDto>();
        int totalSynced = 0;

        try
        {
            var stream = contactClient.StreamContacts(new StreamContactsRequest 
            { 
                TenantId = ByteString.CopyFrom(Guid.Parse(tenantId).ToByteArray()) 
            });

            await foreach (var c in stream.ResponseStream.ReadAllAsync())
            {
                contacts.Add(new ContactDto
                {
                    Id = new Guid(c.Id.Span).ToString(),
                    TenantId = new Guid(c.TenantId.Span).ToString(),
                    Email = c.Email,
                    FirstName = c.FirstName,
                    LastName = c.LastName
                });

                if (contacts.Count >= 1000)
                {
                    await BulkIndexBatchAsync(contacts);
                    totalSynced += contacts.Count;
                    contacts.Clear();
                }
            }

            if (contacts.Count > 0)
            {
                await BulkIndexBatchAsync(contacts);
                totalSynced += contacts.Count;
            }
        }
        catch (RpcException ex)
        {
            logger.LogError(ex, "gRPC error while syncing contacts for tenant {TenantId}", tenantId);
            throw;
        }

        return totalSynced;
    }

    private async Task BulkIndexBatchAsync(List<ContactDto> contacts)
    {
        var response = await elasticsearchClient.BulkAsync(b => b
            .Index(ResourceNames.ElasticsearchIndex.Contacts)
            .IndexMany(contacts, (descriptor, doc) =>
                descriptor.Id(ContactSearchDocument.ComposeEsId(Guid.Parse(doc.TenantId), Guid.Parse(doc.Id)))));

        if (!response.IsValidResponse)
        {
            throw new Exception($"Failed to bulk index contacts: {response.DebugInformation}");
        }
    }

    public class ContactDto
    {
        public required string Id { get; set; }
        public required string TenantId { get; set; }
        public required string Email { get; set; }
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
    }
}
