using Grpc.Core;
using Elastic.Clients.Elasticsearch;
using InboxHero.Shared.Aspire;
using InboxHero.AnalyticsService.Grpc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.DurableTask;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Logging;

namespace InboxHero.AzureFunctions.Maintenance;

public sealed class RebuildEngagementDurable(
    EngagementExport.EngagementExportClient engagementClient,
    ElasticsearchClient elasticsearchClient)
{
    [Function(nameof(RebuildEngagementHttpStarter))]
    public async Task<HttpResponseData> RebuildEngagementHttpStarter(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "maintenance/rebuild-engagement")] HttpRequestData req,
        [DurableClient] DurableTaskClient client,
        FunctionContext executionContext)
    {
        var logger = executionContext.GetLogger(nameof(RebuildEngagementHttpStarter));
        var tenantId = req.Query["tenantId"];

        if (!string.IsNullOrWhiteSpace(tenantId) && !Guid.TryParse(tenantId, out _))
        {
            var badRequest = req.CreateResponse(System.Net.HttpStatusCode.BadRequest);
            await badRequest.WriteStringAsync("Invalid tenantId: must be a valid GUID.", executionContext.CancellationToken);
            return badRequest;
        }

        string instanceId = await client.ScheduleNewOrchestrationInstanceAsync(
            nameof(RebuildEngagementOrchestrator), tenantId, executionContext.CancellationToken);
        logger.LogInformation("Started engagement rebuild orchestration with ID = '{InstanceId}'.", instanceId);

        return await client.CreateCheckStatusResponseAsync(req, instanceId, executionContext.CancellationToken);
    }

    [Function(nameof(RebuildEngagementOrchestrator))]
    public async Task<string> RebuildEngagementOrchestrator(
        [OrchestrationTrigger] TaskOrchestrationContext context)
    {
        var logger = context.CreateReplaySafeLogger(nameof(RebuildEngagementOrchestrator));
        var requestedTenantId = context.GetInput<string>();

        // 1. Discover campaigns — optionally scoped to a specific tenant
        var campaignIds = await context.CallActivityAsync<List<string>>(
            nameof(GetAllCampaignsWithEngagementActivity), requestedTenantId);

        if (campaignIds.Count == 0)
        {
            return "No campaigns found to rebuild.";
        }

        logger.LogInformation("Found {Count} campaigns. Starting parallel rebuild...", campaignIds.Count);

        // 2. Fan-out: Rebuild each campaign in parallel
        var tasks = campaignIds.Select(id =>
            context.CallActivityAsync<int>(nameof(RebuildSingleCampaignEngagementActivity), id)).ToList();

        await Task.WhenAll(tasks);

        var totalEvents = tasks.Sum(t => t.Result);
        var scope = string.IsNullOrWhiteSpace(requestedTenantId) ? "all tenants" : $"tenant {requestedTenantId}";
        return $"Successfully rebuilt engagement indexes for {campaignIds.Count} campaigns ({totalEvents} total events) [{scope}].";
    }

    [Function(nameof(GetAllCampaignsWithEngagementActivity))]
    public async Task<List<string>> GetAllCampaignsWithEngagementActivity(
        [ActivityTrigger] string? tenantId,
        FunctionContext executionContext)
    {
        var campaignIds = new HashSet<string>();

        var grpcRequest = new StreamEngagementRequest();
        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            grpcRequest.TenantId = Google.Protobuf.ByteString.CopyFrom(Guid.Parse(tenantId).ToByteArray());
        }

        try
        {
            var stream = engagementClient.StreamEngagement(
                grpcRequest,
                cancellationToken: executionContext.CancellationToken);
            await foreach (var campaignId in stream.ResponseStream
                .ReadAllAsync(executionContext.CancellationToken)
                .Select(e => e.CampaignId))
            {
                if (campaignId.Length == 16)
                {
                    campaignIds.Add(new Guid(campaignId.Span).ToString("N"));
                }
            }
        }
        catch (RpcException ex)
        {
            throw new InvalidOperationException(
                $"gRPC error while discovering campaigns for rebuild (tenant: {tenantId ?? "all"}).",
                ex);
        }

        return campaignIds.ToList();
    }

    [Function(nameof(RebuildSingleCampaignEngagementActivity))]
    public async Task<int> RebuildSingleCampaignEngagementActivity(
        [ActivityTrigger] string campaignId,
        FunctionContext executionContext)
    {
        var logger = executionContext.GetLogger(nameof(RebuildSingleCampaignEngagementActivity));
        var ct = executionContext.CancellationToken;
        var events = await FetchCampaignEventsAsync(campaignId, logger, ct);

        if (events.Count == 0)
        {
            return 0;
        }

        await IndexContactCampaignInteractionsAsync(events, ct);
        await UpdateCampaignEngagementLookupAsync(campaignId, events, ct);
        await IndexDetailedClicksAsync(events, ct);

        return events.Count;
    }

    private async Task<List<EngagementEventDto>> FetchCampaignEventsAsync(
        string campaignId,
        ILogger logger,
        CancellationToken ct)
    {
        var events = new List<EngagementEventDto>();

        try
        {
            var stream = engagementClient.StreamEngagement(
                new StreamEngagementRequest { CampaignId = campaignId },
                cancellationToken: ct);

            await foreach (var e in stream.ResponseStream.ReadAllAsync(ct))
            {
                if (e.TenantId.Length != 16 || e.ContactId.Length != 16 || e.CampaignId.Length != 16)
                {
                    logger.LogWarning("Skipping event with invalid GUID length. Campaign: {CampaignId}", campaignId);
                    continue;
                }

                events.Add(new EngagementEventDto
                {
                    TenantId = new Guid(e.TenantId.Span).ToString("N"),
                    ContactId = new Guid(e.ContactId.Span).ToString("N"),
                    CampaignId = new Guid(e.CampaignId.Span).ToString("N"),
                    EventType = e.EventType,
                    LinkId = e.LinkId != null && e.LinkId.Length == 16 ? new Guid(e.LinkId.Span).ToString("N") : null,
                    Url = e.Url,
                    Timestamp = e.Timestamp.ToDateTimeOffset()
                });
            }
        }
        catch (RpcException ex)
        {
            throw new InvalidOperationException(
                $"gRPC error while fetching engagement events for campaign {campaignId}.",
                ex);
        }

        return events;
    }

    private async Task IndexContactCampaignInteractionsAsync(List<EngagementEventDto> events, CancellationToken ct)
    {
        var interactions = events
            .Where(e => e.EventType == "EmailOpened")
            .GroupBy(e => new { e.ContactId, e.CampaignId, e.TenantId })
            .Select(g => new
            {
                TenantId = Guid.Parse(g.Key.TenantId),
                ContactId = Guid.Parse(g.Key.ContactId),
                CampaignId = Guid.Parse(g.Key.CampaignId),
                OpenCount = g.Count(),
                LastOpenedAt = g.Max(e => e.Timestamp)
            }).ToList();

        if (interactions.Count == 0)
        {
            return;
        }

        var response = await elasticsearchClient.BulkAsync(b => b
            .Index(ResourceNames.ElasticsearchIndex.ContactCampaignInteractions)
            .UpdateMany(interactions, (u, doc) => u
                .Id($"{doc.TenantId}:{doc.ContactId}:{doc.CampaignId}")
                .Doc(doc)
                .DocAsUpsert(true)),
            ct);

        if (!response.IsValidResponse)
        {
            throw new InvalidOperationException($"Bulk update interactions failed: {response.DebugInformation}");
        }
    }

    private async Task UpdateCampaignEngagementLookupAsync(
        string campaignId,
        List<EngagementEventDto> events,
        CancellationToken ct)
    {
        var openerIds = events.Where(e => e.EventType == "EmailOpened").Select(e => e.ContactId).Distinct().ToArray();
        var clickerIds = events.Where(e => e.EventType == "LinkClicked").Select(e => e.ContactId).Distinct().ToArray();

        var updateResponse = await elasticsearchClient.UpdateAsync<object, object>(
            ResourceNames.ElasticsearchIndex.CampaignEngagements,
            campaignId,
            u => u.Doc(new { openerIds, clickerIds }).DocAsUpsert(true),
            ct);

        if (!updateResponse.IsValidResponse)
        {
            throw new InvalidOperationException($"Update campaign engagement list failed: {updateResponse.DebugInformation}");
        }
    }

    private async Task IndexDetailedClicksAsync(List<EngagementEventDto> events, CancellationToken ct)
    {
        var clicks = events
            .Where(e => e.EventType == "LinkClicked")
            .Select(e => new
            {
                tenantId = Guid.Parse(e.TenantId),
                contactId = Guid.Parse(e.ContactId),
                campaignId = Guid.Parse(e.CampaignId),
                linkId = e.LinkId != null ? Guid.Parse(e.LinkId) : (Guid?)null,
                url = e.Url,
                timestamp = e.Timestamp
            }).ToList();

        if (clicks.Count == 0)
        {
            return;
        }

        var bulkResponse = await elasticsearchClient.BulkAsync(b => b
            .Index(ResourceNames.ElasticsearchIndex.ContactLinkClicks)
            .IndexMany(clicks),
            ct);

        if (!bulkResponse.IsValidResponse)
        {
            throw new InvalidOperationException($"Bulk index link clicks failed: {bulkResponse.DebugInformation}");
        }
    }

    private sealed class EngagementEventDto
    {
        public required string TenantId { get; set; }
        public required string ContactId { get; set; }
        public required string CampaignId { get; set; }
        public required string EventType { get; set; }
        public string? LinkId { get; set; }
        public string? Url { get; set; }
        public DateTimeOffset Timestamp { get; set; }
    }
}
