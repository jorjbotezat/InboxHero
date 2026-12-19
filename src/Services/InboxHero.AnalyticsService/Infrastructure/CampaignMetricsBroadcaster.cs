namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class CampaignMetricsBroadcaster : BackgroundService, ICampaignMetricsBroadcaster
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CampaignMetricsBroadcaster> _logger;
    private readonly bool _hasRedis;

    private readonly ChannelSubscriberHub<(Guid TenantId, Guid CampaignId), CampaignLiveMetricsResponse> _campaignSubscribers;
    private readonly ChannelSubscriberHub<Guid, CampaignLiveMetricsResponse> _tenantSubscribers;
    private readonly ConcurrentDictionary<(Guid TenantId, Guid CampaignId), bool> _dirtyCampaigns = new();

    public CampaignMetricsBroadcaster(
        IServiceScopeFactory scopeFactory,
        ILogger<CampaignMetricsBroadcaster> logger,
        IConnectionMultiplexer? redis = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _hasRedis = redis is not null;

        IChannelBackplane<(Guid TenantId, Guid CampaignId), CampaignLiveMetricsResponse>? campaignBackplane = redis is not null
            ? new RedisChannelBackplane<(Guid TenantId, Guid CampaignId), CampaignLiveMetricsResponse>(
                redis,
                "inboxhero:analytics:campaign",
                static key => $"{key.TenantId:N}:{key.CampaignId:N}",
                AnalyticsJsonContext.Default.CampaignLiveMetricsResponse,
                logger)
            : null;

        IChannelBackplane<Guid, CampaignLiveMetricsResponse>? tenantBackplane = redis is not null
            ? new RedisChannelBackplane<Guid, CampaignLiveMetricsResponse>(
                redis,
                "inboxhero:analytics:tenant",
                static tenantId => $"{tenantId:N}",
                AnalyticsJsonContext.Default.CampaignLiveMetricsResponse,
                logger)
            : null;

        _campaignSubscribers = new ChannelSubscriberHub<(Guid TenantId, Guid CampaignId), CampaignLiveMetricsResponse>(
            capacity: 128,
            backplane: campaignBackplane,
            logger: logger);

        _tenantSubscribers = new ChannelSubscriberHub<Guid, CampaignLiveMetricsResponse>(
            capacity: 256,
            backplane: tenantBackplane,
            logger: logger);
    }

    public void MarkDirty(Guid tenantId, Guid campaignId, bool isCompleted = false)
    {
        _dirtyCampaigns.AddOrUpdate(
            (tenantId, campaignId),
            isCompleted,
            (_, current) => current || isCompleted);
    }

    public void NotifyExecutiveSummaryUpdated(Guid tenantId, Guid campaignId, bool isCompleted = true) =>
        MarkDirty(tenantId, campaignId, isCompleted);

    public async Task<CampaignLiveMetricsResponse?> GetSnapshotAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken)
    {
        try
        {
            _dirtyCampaigns.TryGetValue((tenantId, campaignId), out var isCompleted);
            return await QueryMetricsAsync(tenantId, campaignId, isCompleted, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get live snapshot for campaign {CampaignId}", campaignId);
            return null;
        }
    }

    public IAsyncEnumerable<CampaignLiveMetricsResponse> SubscribeCampaignAsync(
        Guid tenantId,
        Guid campaignId,
        CancellationToken cancellationToken) =>
        _campaignSubscribers.SubscribeAsync((tenantId, campaignId), cancellationToken);

    public IAsyncEnumerable<CampaignLiveMetricsResponse> SubscribeTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken) =>
        _tenantSubscribers.SubscribeAsync(tenantId, cancellationToken);

    public override void Dispose()
    {
        _campaignSubscribers.Dispose();
        _tenantSubscribers.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1000));

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await FlushDirtyCampaignsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during campaign live metrics broadcast flush");
            }
        }
    }

    private async Task FlushDirtyCampaignsAsync(CancellationToken cancellationToken)
    {
        if (_dirtyCampaigns.IsEmpty)
        {
            return;
        }

        var snapshot = _dirtyCampaigns.ToArray();
        foreach (var (key, _) in snapshot)
        {
            var (tenantId, campaignId) = key;

            var hasCampaignSubs = _campaignSubscribers.HasSubscribers(key);
            var hasTenantSubs = _tenantSubscribers.HasSubscribers(tenantId);

            if (!_hasRedis && !hasCampaignSubs && !hasTenantSubs)
            {
                _dirtyCampaigns.TryRemove(key, out _);
                continue;
            }

            // Remove BEFORE querying so any new events arriving during QueryMetricsAsync re-add key to dirty set
            if (!_dirtyCampaigns.TryRemove(key, out var isCompleted))
            {
                continue;
            }

            try
            {
                var metrics = await QueryMetricsAsync(tenantId, campaignId, isCompleted, cancellationToken);
                if (metrics is null)
                {
                    continue;
                }

                if (_hasRedis || hasCampaignSubs)
                {
                    _campaignSubscribers.Publish(key, metrics);
                }

                if (_hasRedis || hasTenantSubs)
                {
                    _tenantSubscribers.Publish(tenantId, metrics);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to broadcast metrics for CampaignId={CampaignId}", campaignId);
            }
        }
    }

    private async Task<CampaignLiveMetricsResponse?> QueryMetricsAsync(
        Guid tenantId,
        Guid campaignId,
        bool isCompleted,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();

        var summaryEntity = await db.CampaignExecutiveSummaries
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.CampaignId == campaignId, cancellationToken);
        var executiveSummary = summaryEntity is null ? null : ExecutiveSummaryMapper.ToResponse(summaryEntity);
        var effectiveIsCompleted = isCompleted || summaryEntity?.Status == ExecutiveSummaryStatus.Completed;

        var (counts, links) = db.Database.IsRelational()
            ? (await QueryRelationalCountsAsync(db, campaignId, tenantId, cancellationToken),
               await QueryRelationalLinksAsync(db, campaignId, tenantId, cancellationToken))
            : (await QueryNonRelationalCountsAsync(db, campaignId, tenantId, cancellationToken),
               await QueryNonRelationalLinksAsync(db, campaignId, tenantId, cancellationToken));

        return new CampaignLiveMetricsResponse(
            campaignId,
            tenantId,
            counts?.EmailsSent ?? 0,
            counts?.EmailsFailed ?? 0,
            counts?.EmailsOpened ?? 0,
            counts?.UniqueOpens ?? 0,
            counts?.TotalClicks ?? 0,
            counts?.UniqueClicks ?? 0,
            effectiveIsCompleted,
            DateTimeOffset.UtcNow,
            links,
            executiveSummary);
    }

    private static Task<AggregatedCounts?> QueryRelationalCountsAsync(
        AnalyticsDbContext db,
        Guid campaignId,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        return db.Database.SqlQueryRaw<AggregatedCounts>(
            """
            SELECT
                COUNT(*) FILTER (WHERE "EventType" = 'EmailSent')                           AS "EmailsSent",
                COUNT(*) FILTER (WHERE "EventType" = 'EmailFailed')                         AS "EmailsFailed",
                COUNT(*) FILTER (WHERE "EventType" = 'EmailOpened')                         AS "EmailsOpened",
                COUNT(DISTINCT "ContactId") FILTER (WHERE "EventType" = 'EmailOpened')      AS "UniqueOpens",
                COUNT(*) FILTER (WHERE "EventType" = 'LinkClicked')                         AS "TotalClicks",
                COUNT(DISTINCT "ContactId") FILTER (WHERE "EventType" = 'LinkClicked')      AS "UniqueClicks"
            FROM "AnalyticsEvents"
            WHERE "CampaignId" = @p0 AND "TenantId" = @p1
            """,
            campaignId, tenantId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static Task<List<LinkSummaryResponse>> QueryRelationalLinksAsync(
        AnalyticsDbContext db,
        Guid campaignId,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        return db.Database.SqlQueryRaw<LinkSummaryResponse>(
            """
            SELECT l."CampaignId",
                   l."Id" AS "LinkId",
                   l."OriginalUrl",
                   COUNT(e."Id") FILTER (WHERE e."EventType" = 'LinkClicked') AS "TotalClicks",
                   COUNT(DISTINCT e."ContactId") FILTER (WHERE e."EventType" = 'LinkClicked') AS "UniqueClicks"
            FROM "CampaignLinks" l
            LEFT JOIN "AnalyticsEvents" e
                ON e."CampaignId" = l."CampaignId"
               AND e."LinkId" = l."Id"
               AND e."EventType" = 'LinkClicked'
            WHERE l."CampaignId" = @p0
              AND l."TenantId" = @p1
            GROUP BY l."CampaignId", l."Id", l."OriginalUrl"
            ORDER BY "TotalClicks" DESC, l."OriginalUrl" ASC
            LIMIT 100
            """,
            campaignId, tenantId)
            .ToListAsync(cancellationToken);
    }

    private static async Task<AggregatedCounts?> QueryNonRelationalCountsAsync(
        AnalyticsDbContext db,
        Guid campaignId,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var baseEvents = db.AnalyticsEvents
            .AsNoTracking()
            .Where(e => e.CampaignId == campaignId && e.TenantId == tenantId);

        return await baseEvents.AggregateCountsAsync(cancellationToken);
    }

    private static async Task<List<LinkSummaryResponse>> QueryNonRelationalLinksAsync(
        AnalyticsDbContext db,
        Guid campaignId,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var campaignLinks = await db.CampaignLinks
            .AsNoTracking()
            .Where(l => l.CampaignId == campaignId && l.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var clickEvents = await db.AnalyticsEvents
            .AsNoTracking()
            .Where(e => e.CampaignId == campaignId && e.TenantId == tenantId && e.EventType == AnalyticsEventType.LinkClicked && e.LinkId != null)
            .Select(e => new { LinkId = e.LinkId!.Value, e.ContactId })
            .ToListAsync(cancellationToken);

        var clicksByLink = clickEvents
            .GroupBy(e => e.LinkId)
            .ToDictionary(g => g.Key, g => (Total: g.LongCount(), Unique: g.Select(x => x.ContactId).Distinct().LongCount()));

        return
        [
            .. campaignLinks
                .Select(l =>
                {
                    clicksByLink.TryGetValue(l.Id, out var stats);
                    return new LinkSummaryResponse(l.CampaignId, l.Id, l.OriginalUrl, stats.Total, stats.Unique);
                })
                .OrderByDescending(l => l.TotalClicks)
        ];
    }
}
