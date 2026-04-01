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

        string instanceId = await client.ScheduleNewOrchestrationInstanceAsync(nameof(RebuildEngagementOrchestrator));
        logger.LogInformation("Started engagement rebuild orchestration with ID = '{instanceId}'.", instanceId);

        return await client.CreateCheckStatusResponseAsync(req, instanceId);
    }

    [Function(nameof(RebuildEngagementOrchestrator))]
    public async Task<string> RebuildEngagementOrchestrator(
        [OrchestrationTrigger] TaskOrchestrationContext context)
    {
        var logger = context.CreateReplaySafeLogger(nameof(RebuildEngagementOrchestrator));

        // 1. Get all campaigns that have engagement data
        var campaignIds = await context.CallActivityAsync<List<string>>(nameof(GetAllCampaignsWithEngagementActivity));
        
        if (campaignIds.Count == 0) return "No campaigns found to rebuild.";

        logger.LogInformation("Found {Count} campaigns. Starting parallel rebuild...", campaignIds.Count);

        // 2. Fan-out: Rebuild each campaign in parallel
        var tasks = campaignIds.Select(id => 
            context.CallActivityAsync<int>(nameof(RebuildSingleCampaignEngagementActivity), id)).ToList();

        await Task.WhenAll(tasks);

        var totalEvents = tasks.Sum(t => t.Result);
        return $"Successfully rebuilt engagement indexes for {campaignIds.Count} campaigns ({totalEvents} total events).";
    }

    [Function(nameof(GetAllCampaignsWithEngagementActivity))]
    public async Task<List<string>> GetAllCampaignsWithEngagementActivity(
        [ActivityTrigger] object? input,
        FunctionContext executionContext)
    {
        var logger = executionContext.GetLogger(nameof(GetAllCampaignsWithEngagementActivity));
        var campaignIds = new HashSet<string>();

        try
        {
            var stream = engagementClient.StreamEngagement(new StreamEngagementRequest());
            await foreach (var e in stream.ResponseStream.ReadAllAsync())
            {
                if (e.CampaignId.Length == 16)
                {
                    campaignIds.Add(new Guid(e.CampaignId.Span).ToString());
                }
            }
        }
        catch (RpcException ex)
        {
            logger.LogError(ex, "gRPC error while discovering campaigns for rebuild.");
            throw;
        }

        return campaignIds.ToList();
    }

    [Function(nameof(RebuildSingleCampaignEngagementActivity))]
    public async Task<int> RebuildSingleCampaignEngagementActivity(
        [ActivityTrigger] string campaignId,
        FunctionContext executionContext)
    {
        var logger = executionContext.GetLogger(nameof(RebuildSingleCampaignEngagementActivity));
        var events = new List<EngagementEventDto>();

        try
        {
            var stream = engagementClient.StreamEngagement(new StreamEngagementRequest 
            { 
                CampaignId = campaignId 
            });

            await foreach (var e in stream.ResponseStream.ReadAllAsync())
            {
                if (e.TenantId.Length != 16 || e.ContactId.Length != 16 || e.CampaignId.Length != 16)
                {
                    logger.LogWarning("Skipping event with invalid GUID length. Campaign: {CampaignId}", campaignId);
                    continue;
                }

                events.Add(new EngagementEventDto
                {
                    TenantId = new Guid(e.TenantId.Span).ToString(),
                    ContactId = new Guid(e.ContactId.Span).ToString(),
                    CampaignId = new Guid(e.CampaignId.Span).ToString(),
                    EventType = e.EventType,
                    LinkId = e.LinkId != null && e.LinkId.Length == 16 ? new Guid(e.LinkId.Span).ToString() : null,
                    Url = e.Url,
                    Timestamp = e.Timestamp.ToDateTimeOffset()
                });
            }
        }
        catch (RpcException ex)
        {
            logger.LogError(ex, "gRPC error while fetching engagement events for campaign {CampaignId}", campaignId);
            throw;
        }

        if (events.Count == 0) return 0;

        // 2. Project to Elasticsearch
        
        // A. Contact Campaign Interactions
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

        if (interactions.Count > 0)
        {
            var response = await elasticsearchClient.BulkAsync(b => b
                .Index(ResourceNames.ElasticsearchIndex.ContactCampaignInteractions)
                .UpdateMany(interactions, (u, doc) => u
                    .Id($"{doc.TenantId}:{doc.ContactId}:{doc.CampaignId}")
                    .Doc(doc)
                    .DocAsUpsert(true)));

            if (!response.IsSuccess())
                throw new Exception($"Bulk update interactions failed: {response.DebugInformation}");
        }

        // B. Campaign Engagement Lookup
        var openerIds = events.Where(e => e.EventType == "EmailOpened").Select(e => e.ContactId).Distinct().ToArray();
        var clickerIds = events.Where(e => e.EventType == "LinkClicked").Select(e => e.ContactId).Distinct().ToArray();

        var updateResponse = await elasticsearchClient.UpdateAsync<object, object>(
            ResourceNames.ElasticsearchIndex.CampaignEngagements,
            campaignId,
            u => u.Doc(new { openerIds, clickerIds }).DocAsUpsert(true));

        if (!updateResponse.IsSuccess())
            throw new Exception($"Update campaign engagement list failed: {updateResponse.DebugInformation}");

        // C. Detailed Clicks
        var clicks = events
            .Where(e => e.EventType == "LinkClicked")
            .Select(e => new
            {
                tenantId = Guid.Parse(e.TenantId),
                contactId = Guid.Parse(e.ContactId),
                campaignId = Guid.Parse(e.CampaignId),
                linkId = e.LinkId != null ? Guid.Parse(e.LinkId) : Guid.Empty,
                url = e.Url,
                timestamp = e.Timestamp
            }).ToList();

        if (clicks.Count > 0)
        {
            var bulkResponse = await elasticsearchClient.BulkAsync(b => b
                .Index(ResourceNames.ElasticsearchIndex.ContactLinkClicks)
                .IndexMany(clicks));

            if (!bulkResponse.IsSuccess())
                throw new Exception($"Bulk index link clicks failed: {bulkResponse.DebugInformation}");
        }

        return events.Count;
    }

    public class EngagementEventDto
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
