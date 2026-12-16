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

        if (campaign.Status is not (CampaignStatus.Scheduled or CampaignStatus.Starting))
        {
            logger.LogWarning(
                "Campaign {CampaignId} is in status {Status} — ignoring CampaignStartingDomainEvent",
                campaign.Id, campaign.Status);
            return;
        }

        try
        {
            await PrepareAndStartCampaignAsync(request, campaign, cancellationToken);
        }
        catch (Exception ex) when (!IsRetryableOrCanceled(ex, cancellationToken))
        {
            logger.LogError(ex, "Permanent error in campaign {CampaignId} processing", campaign.Id);
            if (campaign.Status is CampaignStatus.Scheduled or CampaignStatus.Starting)
            {
                campaign.Failed();
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }
    }

    private async Task PrepareAndStartCampaignAsync(
        CampaignStartingDomainEvent request,
        Campaign campaign,
        CancellationToken cancellationToken)
    {
        if (campaign.Status == CampaignStatus.Scheduled)
        {
            campaign.Starting();
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var ttl = TimeSpan.FromDays(30);
        await CacheContacts(request, campaign, ttl, cancellationToken);
        await CacheHtmlTemplate(campaign, ttl, cancellationToken);
        await CacheCampaignMetadata(campaign, ttl);
        await CacheSegment(campaign, ttl, cancellationToken);

        campaign.Start();
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static bool IsRetryableOrCanceled(Exception ex, CancellationToken cancellationToken) =>
        ex switch
        {
            OperationCanceledException when cancellationToken.IsCancellationRequested => true,
            RpcException { StatusCode: StatusCode.Unavailable or StatusCode.DeadlineExceeded or StatusCode.ResourceExhausted or StatusCode.Aborted } => true,
            RedisException => true,
            TimeoutException => true,
            DbUpdateConcurrencyException => true,
            _ => false
        };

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
            campaign.CacheHtmlTemplateKey,
            JsonSerializer.Serialize(cachedTemplate, JsonOptions),
            ttl);
        await _redisDb.StringSetAsync(campaign.CacheLinksKey, JsonSerializer.Serialize(extractedLinks, JsonOptions), ttl);
    }

    private async Task CacheContacts(CampaignStartingDomainEvent request, Campaign campaign, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var contactCount = 0;
        const int batchSize = 2000;

        using var streamingCall = listCampaignServiceClient.StreamSegmentContacts(
            new StreamSegmentContactsRequest
            {
                SegmentId = campaign.SegmentId.ToString(),
                TenantId = campaign.TenantId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(15),
            cancellationToken: cancellationToken);

        List<HashEntry> hashEntries = [with(capacity: batchSize)];
        List<RedisValue> pendingMembers = [with(capacity: batchSize)];

        await foreach (var contact in streamingCall.ResponseStream.ReadAllAsync(cancellationToken))
        {
            if (string.IsNullOrEmpty(contact.Id) || string.IsNullOrEmpty(contact.ContentJson))
            {
                continue;
            }

            hashEntries.Add(new HashEntry(contact.Id, contact.ContentJson));
            pendingMembers.Add(contact.Id);

            if (hashEntries.Count >= batchSize)
            {
                await FlushContactBatchAsync(campaign, hashEntries, pendingMembers);
                contactCount += hashEntries.Count;
                hashEntries.Clear();
                pendingMembers.Clear();
            }
        }

        if (hashEntries.Count > 0)
        {
            await FlushContactBatchAsync(campaign, hashEntries, pendingMembers);
            contactCount += hashEntries.Count;
        }

        if (contactCount > 0)
        {
            await _redisDb.KeyExpireAsync(campaign.CacheContactsKey, ttl);
            await _redisDb.KeyExpireAsync(campaign.CachePendingContactsKey, ttl);
        }

        logger.LogInformation("Resolved and cached {Count} contacts for CampaignId: {CampaignId}, SegmentId: {SegmentId} with TTL: {Ttl}",
            contactCount, request.CampaignId, campaign.SegmentId, ttl);
    }

    private async Task FlushContactBatchAsync(
        Campaign campaign,
        List<HashEntry> hashEntries,
        List<RedisValue> pendingMembers)
    {
        await _redisDb.HashSetAsync(campaign.CacheContactsKey, [.. hashEntries]);
        await _redisDb.SetAddAsync(campaign.CachePendingContactsKey, [.. pendingMembers]);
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
        await _redisDb.StringSetAsync(campaign.CacheMetadataKey, JsonSerializer.Serialize(metadata, JsonOptions), ttl);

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

        await _redisDb.StringSetAsync(campaign.CacheSegmentationKey, JsonSerializer.Serialize(segment, JsonOptions), ttl);

        logger.LogInformation("Cached segment {SegmentId} for CampaignId: {CampaignId}", segment.SegmentId, campaign.Id);
    }

}
