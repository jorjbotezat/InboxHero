namespace InboxHero.CampaignService.Grpc.Services;

public sealed class JourneyCampaignsGrpcService(
    CampaignDbContext dbContext,
    GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceClient getHtmlEmailTemplateClient,
    IConnectionMultiplexer redisConnection,
    ILogger<JourneyCampaignsGrpcService> logger)
    : JourneyCampaignsService.JourneyCampaignsServiceBase
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromDays(30);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IDatabase _redisDb = redisConnection.GetDatabase();

    public override async Task<JourneyStepCampaignResponse> CreateOrUpdateJourneyStepCampaign(
        CreateOrUpdateJourneyStepCampaignRequest request,
        ServerCallContext context)
    {
        var tenantId = ParseRequiredGuid(request.TenantId, nameof(request.TenantId));
        var templateId = ParseRequiredGuid(request.TemplateId, nameof(request.TemplateId));
        var journeyId = ParseOptionalGuid(request.JourneyId);
        var campaignId = ParseOptionalGuid(request.CampaignId);

        Campaign campaign;
        if (campaignId.HasValue)
        {
            campaign = await LoadJourneyStepCampaignAsync(tenantId, campaignId.Value, context.CancellationToken);
            campaign.UpdateJourneyStep(
                request.Name,
                templateId,
                request.FromName,
                request.FromEmail,
                request.Subject,
                journeyId);
        }
        else
        {
            campaign = Campaign.CreateJourneyStep(
                tenantId,
                request.Name,
                templateId,
                request.FromName,
                request.FromEmail,
                request.Subject,
                journeyId);
            await dbContext.Campaigns.AddAsync(campaign, context.CancellationToken);
        }

        await dbContext.SaveChangesAsync(context.CancellationToken);
        logger.LogInformation("Saved JourneyStep campaign {CampaignId} for TenantId {TenantId}", campaign.Id, tenantId);
        return ToResponse(campaign);
    }

    public override async Task<JourneyStepCampaignResponse> ActivateJourneyStepCampaign(
        JourneyStepCampaignActionRequest request,
        ServerCallContext context)
    {
        var tenantId = ParseRequiredGuid(request.TenantId, nameof(request.TenantId));
        var campaignId = ParseRequiredGuid(request.CampaignId, nameof(request.CampaignId));
        var campaign = await LoadJourneyStepCampaignAsync(tenantId, campaignId, context.CancellationToken);

        await HydrateCacheAsync(campaign, context.CancellationToken);
        campaign.ActivateJourneyStep();
        await dbContext.SaveChangesAsync(context.CancellationToken);

        logger.LogInformation("Activated JourneyStep campaign {CampaignId} for TenantId {TenantId}", campaign.Id, tenantId);
        return ToResponse(campaign);
    }

    public override async Task<JourneyStepCacheHydratedResponse> EnsureJourneyStepCacheHydrated(
        JourneyStepCampaignActionRequest request,
        ServerCallContext context)
    {
        var tenantId = ParseRequiredGuid(request.TenantId, nameof(request.TenantId));
        var campaignId = ParseRequiredGuid(request.CampaignId, nameof(request.CampaignId));
        var campaign = await LoadJourneyStepCampaignAsync(tenantId, campaignId, context.CancellationToken);

        var hasTemplate = await _redisDb.KeyExistsAsync(campaign.CacheHtmlTemplateKey);
        var hasMetadata = await _redisDb.KeyExistsAsync(campaign.CacheMetadataKey);
        var hasLinks = await _redisDb.KeyExistsAsync(campaign.CacheLinksKey);

        if (hasTemplate && hasMetadata && hasLinks)
        {
            await RefreshCacheTtlAsync(campaign);
            return ToHydratedResponse(campaign, hydrated: false);
        }

        await HydrateCacheAsync(campaign, context.CancellationToken);
        logger.LogInformation("Re-hydrated Redis cache for JourneyStep campaign {CampaignId}", campaign.Id);
        return ToHydratedResponse(campaign, hydrated: true);
    }

    public override async Task<JourneyStepCampaignResponse> ArchiveJourneyStepCampaign(
        JourneyStepCampaignActionRequest request,
        ServerCallContext context)
    {
        var tenantId = ParseRequiredGuid(request.TenantId, nameof(request.TenantId));
        var campaignId = ParseRequiredGuid(request.CampaignId, nameof(request.CampaignId));
        var campaign = await LoadJourneyStepCampaignAsync(tenantId, campaignId, context.CancellationToken);

        campaign.ArchiveJourneyStep();
        await dbContext.SaveChangesAsync(context.CancellationToken);

        logger.LogInformation("Archived JourneyStep campaign {CampaignId} for TenantId {TenantId}", campaign.Id, tenantId);
        return ToResponse(campaign);
    }

    private async Task<Campaign> LoadJourneyStepCampaignAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken)
    {
        var campaign = await dbContext.Campaigns
            .FirstOrDefaultAsync(c => c.Id == campaignId && c.TenantId == tenantId, cancellationToken)
            ?? throw new RpcException(new Status(StatusCode.NotFound, $"Campaign {campaignId} not found."));

        if (campaign.Kind != CampaignKind.JourneyStep)
        {
            throw new RpcException(new Status(
                StatusCode.FailedPrecondition,
                $"Campaign {campaignId} is not a JourneyStep campaign."));
        }

        return campaign;
    }

    private async Task HydrateCacheAsync(Campaign campaign, CancellationToken cancellationToken)
    {
        var htmlContent = await getHtmlEmailTemplateClient.GetHtmlEmailTemplateAsync(
            new GetHtmlEmailTemplateRequest
            {
                TemplateId = campaign.TemplateId.ToString(),
                TenantId = campaign.TenantId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(2),
            cancellationToken: cancellationToken);

        var (htmlTemplate, extractedLinks) = HtmlLinkExtractor.ExtractAndReplace(htmlContent.HtmlContent);
        var cachedTemplate = new CachedCampaignTemplate
        {
            TemplateId = campaign.TemplateId,
            HtmlTemplate = htmlTemplate
        };

        var metadata = new CachedCampaignMetadata
        {
            FromName = campaign.FromName,
            FromEmail = campaign.FromEmail,
            Subject = campaign.Subject,
            Name = campaign.Name
        };

        await _redisDb.StringSetAsync(
            campaign.CacheHtmlTemplateKey,
            JsonSerializer.Serialize(cachedTemplate, JsonOptions),
            CacheTtl);
        await _redisDb.StringSetAsync(
            campaign.CacheLinksKey,
            JsonSerializer.Serialize(extractedLinks, JsonOptions),
            CacheTtl);
        await _redisDb.StringSetAsync(
            campaign.CacheMetadataKey,
            JsonSerializer.Serialize(metadata, JsonOptions),
            CacheTtl);
    }

    private async Task RefreshCacheTtlAsync(Campaign campaign)
    {
        await _redisDb.KeyExpireAsync(campaign.CacheHtmlTemplateKey, CacheTtl);
        await _redisDb.KeyExpireAsync(campaign.CacheMetadataKey, CacheTtl);
        await _redisDb.KeyExpireAsync(campaign.CacheLinksKey, CacheTtl);
    }

    private static Guid ParseRequiredGuid(string value, string fieldName) =>
        Guid.TryParse(value, out var parsed) && parsed != Guid.Empty
            ? parsed
            : throw new RpcException(new Status(StatusCode.InvalidArgument, $"Invalid {fieldName}."));

    private static Guid? ParseOptionalGuid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Guid.TryParse(value, out var parsed) && parsed != Guid.Empty
            ? parsed
            : throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid GUID value."));
    }

    private static JourneyStepCampaignResponse ToResponse(Campaign campaign) =>
        new()
        {
            CampaignId = campaign.Id.ToString(),
            TenantId = campaign.TenantId.ToString(),
            JourneyId = campaign.JourneyId?.ToString() ?? string.Empty,
            Name = campaign.Name,
            Status = campaign.Status.ToString(),
            CacheHtmlTemplateKey = campaign.CacheHtmlTemplateKey,
            CacheMetadataKey = campaign.CacheMetadataKey,
            CacheLinksKey = campaign.CacheLinksKey
        };

    private static JourneyStepCacheHydratedResponse ToHydratedResponse(Campaign campaign, bool hydrated) =>
        new()
        {
            CampaignId = campaign.Id.ToString(),
            Hydrated = hydrated,
            CacheHtmlTemplateKey = campaign.CacheHtmlTemplateKey,
            CacheMetadataKey = campaign.CacheMetadataKey,
            CacheLinksKey = campaign.CacheLinksKey
        };
}
