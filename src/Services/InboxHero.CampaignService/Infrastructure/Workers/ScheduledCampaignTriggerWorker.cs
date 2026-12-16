namespace InboxHero.CampaignService.Infrastructure.Workers;

public sealed class ScheduledCampaignTriggerWorker : BackgroundService
{
    private const int DefaultBatchSize = 50;
    private static readonly TimeSpan DefaultPollingInterval = TimeSpan.FromSeconds(15);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ScheduledCampaignTriggerWorker> _logger;
    private readonly TimeSpan _pollingInterval;
    private readonly int _batchSize;

    public ScheduledCampaignTriggerWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<ScheduledCampaignTriggerWorker> logger)
        : this(scopeFactory, logger, DefaultPollingInterval, DefaultBatchSize)
    {
    }

    internal ScheduledCampaignTriggerWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<ScheduledCampaignTriggerWorker> logger,
        TimeSpan pollingInterval,
        int batchSize)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _pollingInterval = pollingInterval;
        _batchSize = batchSize;
    }

    public async Task<int> TriggerDueCampaignsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<CampaignDbContext>();
        var utcNow = DateTime.UtcNow;

        return dbContext.Database.IsRelational()
            ? await ClaimDueCampaignsRelationalAsync(dbContext, utcNow, cancellationToken)
            : await ClaimDueCampaignsInMemoryAsync(dbContext, utcNow, cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "ScheduledCampaignTriggerWorker started (interval={Interval}s, batch={Batch})",
            _pollingInterval.TotalSeconds, _batchSize);

        using var timer = new PeriodicTimer(_pollingInterval);

        while (!stoppingToken.IsCancellationRequested)
        {
            await RunIterationAsync(stoppingToken);

            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task RunIterationAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var claimed = await TriggerDueCampaignsAsync(stoppingToken);
                if (claimed < _batchSize)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error triggering scheduled campaigns");
        }
    }

    private async Task<int> ClaimDueCampaignsRelationalAsync(
        CampaignDbContext dbContext,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var scheduledStatus = (int)CampaignStatus.Scheduled;

        var dueCampaigns = await RelationalQueryableExtensions.FromSql(
                dbContext.Campaigns,
                $"""
                SELECT TOP ({_batchSize}) *
                FROM [Campaigns] WITH (UPDLOCK, ROWLOCK, READPAST)
                WHERE [Status] = {scheduledStatus} AND [ScheduledAt] <= {utcNow}
                ORDER BY [ScheduledAt], [Id]
                """)
            .ToListAsync(cancellationToken);

        if (dueCampaigns.Count == 0)
        {
            return 0;
        }

        TransitionAndEnqueueOutbox(dbContext, dueCampaigns, utcNow);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        _logger.LogInformation("Claimed and triggered {Count} scheduled campaign(s)", dueCampaigns.Count);
        return dueCampaigns.Count;
    }

    private async Task<int> ClaimDueCampaignsInMemoryAsync(
        CampaignDbContext dbContext,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var dueCampaigns = await dbContext.Campaigns
            .Where(c => c.Status == CampaignStatus.Scheduled && c.ScheduledAt <= utcNow)
            .OrderBy(c => c.ScheduledAt)
            .ThenBy(c => c.Id)
            .Take(_batchSize)
            .ToListAsync(cancellationToken);

        if (dueCampaigns.Count == 0)
        {
            return 0;
        }

        TransitionAndEnqueueOutbox(dbContext, dueCampaigns, utcNow);
        await dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Claimed and triggered {Count} scheduled campaign(s)", dueCampaigns.Count);
        return dueCampaigns.Count;
    }

    private static void TransitionAndEnqueueOutbox(
        CampaignDbContext dbContext,
        List<Campaign> dueCampaigns,
        DateTime utcNow)
    {
        foreach (var campaign in dueCampaigns)
        {
            campaign.Starting();

            var evt = new CampaignStartingDomainEvent
            {
                CampaignId = campaign.Id,
                TenantId = campaign.TenantId
            };

            dbContext.OutboxMessages.Add(new OutboxMessage
            {
                Id = Guid.NewGuid().ToString(),
                Type = nameof(CampaignStartingDomainEvent),
                Payload = JsonSerializer.Serialize(evt, JsonOptions),
                OccurredOn = utcNow,
                Processed = false,
                TenantId = campaign.TenantId
            });
        }
    }
}
