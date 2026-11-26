using System.Globalization;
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
            await badRequest.WriteStringAsync("Invalid tenantId: must be a valid GUID.", executionContext.CancellationToken);
            return badRequest;
        }

        string instanceId = await client.ScheduleNewOrchestrationInstanceAsync(
            nameof(SyncContactsOrchestrator), tenantId, executionContext.CancellationToken);
        logger.LogInformation("Started contact sync orchestration with ID = '{InstanceId}'.", instanceId);

        return await client.CreateCheckStatusResponseAsync(req, instanceId, executionContext.CancellationToken);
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
        var response = await contactClient.GetTenantsAsync(
            new GetTenantsRequest(),
            cancellationToken: executionContext.CancellationToken);
        return response.TenantIds.Select(id => new Guid(id.ToByteArray()).ToString()).ToList();
    }

    [Function(nameof(SyncSingleTenantContactsGrpcActivity))]
    public async Task<int> SyncSingleTenantContactsGrpcActivity(
        [ActivityTrigger] string tenantId,
        FunctionContext executionContext)
    {
        var parsedTenantId = Guid.Parse(tenantId);
        var contacts = new List<ContactSearchDocument>();
        int totalSynced = 0;

        try
        {
            var stream = contactClient.StreamContacts(
                new StreamContactsRequest
                {
                    TenantId = ByteString.CopyFrom(parsedTenantId.ToByteArray())
                },
                cancellationToken: executionContext.CancellationToken);

            await foreach (var c in stream.ResponseStream.ReadAllAsync(executionContext.CancellationToken))
            {
                var customFields = new ContactCustomFieldsDocument();
                foreach (var (k, v) in c.CustomStringFields)
                {
                    customFields.Strings[k] = v;
                }

                foreach (var (k, v) in c.CustomNumberFields)
                {
                    customFields.Numbers[k] = v;
                }

                foreach (var (k, v) in c.CustomDateFields)
                {
                    if (DateTimeOffset.TryParse(
                            v,
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                            out var dto))
                    {
                        customFields.Dates[k] = dto;
                    }
                }

                foreach (var (k, v) in c.CustomBooleanFields)
                {
                    customFields.Booleans[k] = v;
                }

                var createdAt = c.HasCreatedAt &&
                                DateTime.TryParse(
                                    c.CreatedAt,
                                    CultureInfo.InvariantCulture,
                                    DateTimeStyles.RoundtripKind,
                                    out var parsedCreatedAt)
                    ? parsedCreatedAt
                    : DateTime.UtcNow;

                DateTime? lastModifiedAt = c.HasLastModifiedAt &&
                                           DateTime.TryParse(
                                               c.LastModifiedAt,
                                               CultureInfo.InvariantCulture,
                                               DateTimeStyles.RoundtripKind,
                                               out var parsedModifiedAt)
                    ? parsedModifiedAt
                    : null;

                contacts.Add(new ContactSearchDocument
                {
                    Id = new Guid(c.Id.Span),
                    TenantId = new Guid(c.TenantId.Span),
                    Email = c.Email,
                    FirstName = c.HasFirstName ? c.FirstName : null,
                    LastName = c.HasLastName ? c.LastName : null,
                    PhoneNumber = c.HasPhoneNumber ? c.PhoneNumber : null,
                    Company = c.HasCompany ? c.Company : null,
                    JobTitle = c.HasJobTitle ? c.JobTitle : null,
                    CustomFields = customFields,
                    CreatedAt = createdAt,
                    LastModifiedAt = lastModifiedAt
                });

                if (contacts.Count >= 1000)
                {
                    await BulkIndexBatchAsync(parsedTenantId, contacts);
                    totalSynced += contacts.Count;
                    contacts.Clear();
                }
            }

            if (contacts.Count > 0)
            {
                await BulkIndexBatchAsync(parsedTenantId, contacts);
                totalSynced += contacts.Count;
            }
        }
        catch (RpcException ex)
        {
            throw new InvalidOperationException(
                $"gRPC error while syncing contacts for tenant {tenantId}.",
                ex);
        }

        return totalSynced;
    }

    private async Task BulkIndexBatchAsync(Guid tenantId, List<ContactSearchDocument> contacts)
    {
        var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(tenantId);
        var response = await elasticsearchClient.BulkAsync(b => b
            .Index(tenantIndex)
            .IndexMany(contacts, (descriptor, doc) =>
                descriptor.Id(ContactSearchDocument.ComposeEsId(doc.TenantId, doc.Id))));

        if (!response.IsValidResponse)
        {
            throw new InvalidOperationException($"Failed to bulk index contacts into '{tenantIndex}': {response.DebugInformation}");
        }
    }
}
