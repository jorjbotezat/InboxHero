
namespace InboxHero.CampaignService.EventHandlers;

public sealed class CampaignStartingDomainEventHandler(
    ILogger<CampaignStartingDomainEventHandler> logger,
    CampaignDbContext dbContext,
    ListSegmentContactsService.ListSegmentContactsServiceClient listCampaignServiceClient,
    GetSegmentService.GetSegmentServiceClient getSegmentServiceClient,
    GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceClient getHtmlEmailTemplateClient,
    IConnectionMultiplexer redisConnection
    ) : IRequestHandler<CampaignStartingDomainEvent>
{
    private readonly IDatabase _redisDb = redisConnection.GetDatabase();
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    public async Task Handle(CampaignStartingDomainEvent request, CancellationToken cancellationToken)
    {
        logger.LogInformation("Handling CampaignStartingDomainEvent for CampaignId: {CampaignId}, TenantId: {TenantId}",
            request.CampaignId, request.TenantId);

        Campaign? campaign = await dbContext.Campaigns
            .FirstOrDefaultAsync(c => c.Id == request.CampaignId && c.TenantId == request.TenantId, cancellationToken);

        if (campaign is null)
        {
            logger.LogWarning("Campaign with ID: {CampaignId} not found for TenantId: {TenantId}", request.CampaignId, request.TenantId);
            return;

        }
        try
        {
            campaign.Starting();
            await dbContext.SaveChangesAsync(cancellationToken);

            var ttl = TimeSpan.FromDays(30);
            await CacheContacts(request, campaign, ttl, cancellationToken);

            await CacheHtmlTemplate(campaign, ttl, cancellationToken);

            await CacheCampaignMetadata(campaign, ttl);

            await CacheSegment(campaign, ttl, cancellationToken);

            campaign.Start();
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error in campaign {campaignId} processing", campaign.Id);
            campaign.Failed();
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task CacheHtmlTemplate(Campaign campaign, TimeSpan ttl, CancellationToken cancellationToken)
    {  
        var htmlContent = await getHtmlEmailTemplateClient.GetHtmlEmailTemplateAsync(
            new GetHtmlEmailTemplateRequest
            {
                TemplateId = campaign.TemplateId.ToString(),
                TenantId = campaign.TenantId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(2),
            cancellationToken: cancellationToken);

        (var htmlTemplate, var extractedLinks) = HtmlLinkExtractor.ExtractAndReplace(htmlContent.HtmlContent);

        var cachedTemplate = new CachedCampaignTemplate
        {
            TemplateId = campaign.TemplateId,
            HtmlTemplate = htmlTemplate
        };

        await _redisDb.StringSetAsync(
            CampaignCacheKeys.HtmlTemplate(campaign.TenantId, campaign.Id),
            JsonSerializer.Serialize(cachedTemplate, JsonOptions),
            ttl);
        await _redisDb.StringSetAsync(
            CampaignCacheKeys.Links(campaign.TenantId, campaign.Id), 
            JsonSerializer.Serialize(extractedLinks, JsonOptions), 
            ttl);
    }

    private async Task CacheContacts(CampaignStartingDomainEvent request, Campaign campaign, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var contactCount = 0;
        const int batchSize = 200;

        using var streamingCall = listCampaignServiceClient.StreamSegmentContacts(
            new StreamSegmentContactsRequest
            {
                SegmentId = campaign.SegmentId.ToString(),
                TenantId = campaign.TenantId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(5),
            cancellationToken: cancellationToken);

        var buffer = new List<(string Id, string Json)>(batchSize);

        await foreach (var contact in streamingCall.ResponseStream.ReadAllAsync(cancellationToken))
        {
            var contactDocument = JsonSerializer.Deserialize<ContactSearchDocument>(contact.ContentJson, JsonOptions);
            if (contactDocument is null)
            {
                continue;
            }

            buffer.Add((contactDocument.Id.ToString(), JsonSerializer.Serialize(contactDocument, JsonOptions)));

            if (buffer.Count >= batchSize)
            {
                await FlushContactBatchAsync(campaign, buffer);
                contactCount += buffer.Count;
                buffer.Clear();
            }
        }

        if (buffer.Count > 0)
        {
            await FlushContactBatchAsync(campaign, buffer);
            contactCount += buffer.Count;
        }

        if (contactCount > 0)
        {
            await _redisDb.KeyExpireAsync(CampaignCacheKeys.Contacts(campaign.TenantId, campaign.Id), ttl);
            await _redisDb.KeyExpireAsync(CampaignCacheKeys.PendingContacts(campaign.TenantId, campaign.Id), ttl);
        }

        logger.LogInformation("Resolved and cached {Count} contacts for CampaignId: {CampaignId}, SegmentId: {SegmentId} with TTL: {Ttl}",
            contactCount, request.CampaignId, campaign.SegmentId, ttl);
    }

    private async Task FlushContactBatchAsync(Campaign campaign, List<(string Id, string Json)> contacts)
    {
        var batch = _redisDb.CreateBatch();
        var tasks = new List<Task>(contacts.Count * 2);

        foreach (var (id, json) in contacts)
        {
            tasks.Add(batch.HashSetAsync(CampaignCacheKeys.Contacts(campaign.TenantId, campaign.Id), id, json));
            tasks.Add(batch.SetAddAsync(CampaignCacheKeys.PendingContacts(campaign.TenantId, campaign.Id), id));
        }

        batch.Execute();
        await Task.WhenAll(tasks);
    }

    private async Task CacheCampaignMetadata(Campaign campaign, TimeSpan ttl)
    {
        var metadata = new CachedCampaignMetadata
        {
            FromName = campaign.FromName,
            FromEmail = campaign.FromEmail,
            Subject = campaign.Subject,
            Name = campaign.Name
        };
        await _redisDb.StringSetAsync(
            CampaignCacheKeys.Metadata(campaign.TenantId, campaign.Id), 
            JsonSerializer.Serialize(metadata, JsonOptions), 
            ttl);

        logger.LogInformation("Cached campaign metadata for CampaignId: {CampaignId}", campaign.Id);
    }

    private async Task CacheSegment(Campaign campaign, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var segment = await getSegmentServiceClient.GetSegmentAsync(
            new GetSegmentRequest
            {
                SegmentId = campaign.SegmentId.ToString(),
                TenantId = campaign.TenantId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(2),
            cancellationToken: cancellationToken);

        await _redisDb.StringSetAsync(
            CampaignCacheKeys.Segmentation(campaign.TenantId, campaign.SegmentId), 
            JsonSerializer.Serialize(segment, JsonOptions), 
            ttl);

        logger.LogInformation("Cached segment {SegmentId} for CampaignId: {CampaignId}", segment.SegmentId, campaign.Id);
    }

}
