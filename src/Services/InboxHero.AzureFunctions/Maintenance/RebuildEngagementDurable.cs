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
        [OrchestrationTrigger] TaskOrchestrationContext context,
        string? requestedTenantId)
    {
        var logger = context.CreateReplaySafeLogger(nameof(RebuildEngagementOrchestrator));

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
                .Select(e => e.CampaignId)
                .WithCancellation(executionContext.CancellationToken))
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

        return [.. campaignIds];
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

    private async Task<List<EngagementEventItem>> FetchCampaignEventsAsync(
        string campaignId,
        ILogger logger,
        CancellationToken ct)
    {
        var events = new List<EngagementEventItem>();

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

                events.Add(new EngagementEventItem
                {
                    TenantId = new Guid(e.TenantId.Span).ToString("N"),
                    ContactId = new Guid(e.ContactId.Span).ToString("D"),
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

    private async Task IndexContactCampaignInteractionsAsync(List<EngagementEventItem> events, CancellationToken ct)
    {
        var interactions = events
            .Where(e => e.EventType == "EmailOpened")
            .GroupBy(e => new { e.ContactId, e.CampaignId, e.TenantId })
            .Select(g => new
            {
                tenantId = Guid.Parse(g.Key.TenantId),
                contactId = Guid.Parse(g.Key.ContactId),
                campaignId = Guid.Parse(g.Key.CampaignId),
                openCount = g.Count(),
                lastOpenedAt = g.Max(e => e.Timestamp)
            }).ToList();

        if (interactions.Count == 0)
        {
            return;
        }

        var response = await elasticsearchClient.BulkAsync(b => b
            .Index(ResourceNames.ElasticsearchIndex.ContactCampaignInteractions)
            .UpdateMany(interactions, (u, doc) => u
                .Id($"{doc.tenantId:N}:{doc.contactId:N}:{doc.campaignId:N}")
                .Doc(doc)
                .DocAsUpsert(true)),
            ct);

        if (!response.IsValidResponse || response.Errors)
        {
            throw new InvalidOperationException($"Bulk update interactions failed: {response.DebugInformation}");
        }
    }

    private async Task UpdateCampaignEngagementLookupAsync(
        string campaignId,
        List<EngagementEventItem> events,
        CancellationToken ct)
    {
        var campaignDocId = Guid.Parse(campaignId).ToString("N");
        var sentIds = DistinctContactIds(events, "EmailSent");
        var failedIds = DistinctContactIds(events, "EmailFailed");
        var openerIds = DistinctContactIds(events, "EmailOpened");
        var clickerIds = DistinctContactIds(events, "LinkClicked");

        List<(string Id, CampaignEngagementLookupDoc Doc)> documents =
        [
            (campaignDocId, new CampaignEngagementLookupDoc(sentIds, failedIds, openerIds, clickerIds))
        ];

        var linkDocuments = events
            .Where(e => e.EventType == "LinkClicked" && !string.IsNullOrEmpty(e.LinkId))
            .GroupBy(e => e.LinkId!)
            .Select(group => (
                Id: $"{campaignDocId}:{group.Key}",
                Doc: new CampaignEngagementLookupDoc(
                    [],
                    [],
                    [],
                    group.Select(e => e.ContactId).Distinct().ToArray())));

        documents.AddRange(linkDocuments);

        var bulkResponse = await elasticsearchClient.BulkAsync(b =>
        {
            b.Index(ResourceNames.ElasticsearchIndex.CampaignEngagements);
            foreach (var (id, doc) in documents)
            {
                b.Update<CampaignEngagementLookupDoc, CampaignEngagementLookupDoc>(u => u
                    .Id(id)
                    .Doc(doc)
                    .DocAsUpsert(true));
            }
        }, ct);

        if (!bulkResponse.IsValidResponse || bulkResponse.Errors)
        {
            throw new InvalidOperationException($"Update campaign engagement list failed: {bulkResponse.DebugInformation}");
        }
    }

    private static string[] DistinctContactIds(List<EngagementEventItem> events, string eventType) =>
        events
            .Where(e => e.EventType == eventType)
            .Select(e => e.ContactId)
            .Distinct()
            .ToArray();

    private async Task IndexDetailedClicksAsync(List<EngagementEventItem> events, CancellationToken ct)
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

        if (!bulkResponse.IsValidResponse || bulkResponse.Errors)
        {
            throw new InvalidOperationException($"Bulk index link clicks failed: {bulkResponse.DebugInformation}");
        }
    }

    private sealed record CampaignEngagementLookupDoc(
        [property: JsonPropertyName("sentIds")] string[] SentIds,
        [property: JsonPropertyName("failedIds")] string[] FailedIds,
        [property: JsonPropertyName("openerIds")] string[] OpenerIds,
        [property: JsonPropertyName("clickerIds")] string[] ClickerIds);

    private sealed class EngagementEventItem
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
