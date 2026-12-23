namespace InboxHero.CampaignService.Infrastructure.Workers;

public sealed class ScheduledCampaignTriggerWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ScheduledCampaignTriggerWorker> logger,
    TimeSpan pollingInterval,
    int batchSize) : BackgroundService
{
    private const int DefaultBatchSize = 50;
    private static readonly TimeSpan DefaultPollingInterval = TimeSpan.FromSeconds(15);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [ActivatorUtilitiesConstructor]
    public ScheduledCampaignTriggerWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<ScheduledCampaignTriggerWorker> logger)
        : this(scopeFactory, logger, DefaultPollingInterval, DefaultBatchSize)
    {
    }

    public async Task<int> TriggerDueCampaignsAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<CampaignDbContext>();
        var utcNow = DateTime.UtcNow;

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var dueCampaigns = await LoadDueCampaignsAsync(dbContext, utcNow, cancellationToken);
        if (dueCampaigns.Count == 0)
        {
            return 0;
        }

        TransitionAndEnqueueOutbox(dbContext, dueCampaigns, utcNow);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Claimed and triggered {Count} scheduled campaign(s)", dueCampaigns.Count);
        return dueCampaigns.Count;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "ScheduledCampaignTriggerWorker started (interval={Interval}s, batch={Batch})",
            pollingInterval.TotalSeconds, batchSize);

        using var timer = new PeriodicTimer(pollingInterval);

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
                if (claimed < batchSize)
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
            logger.LogError(ex, "Error triggering scheduled campaigns");
        }
    }

    private Task<List<Campaign>> LoadDueCampaignsAsync(
        CampaignDbContext dbContext,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.IsRelational())
        {
            var broadcastKind = (int)CampaignKind.Broadcast;
            var scheduledStatus = (int)CampaignStatus.Scheduled;
            return RelationalQueryableExtensions.FromSql(
                    dbContext.Campaigns,
                    $"""
                    SELECT TOP ({batchSize}) *
                    FROM [Campaigns] WITH (UPDLOCK, ROWLOCK, READPAST)
                    WHERE [Kind] = {broadcastKind} AND [Status] = {scheduledStatus} AND [ScheduledAt] <= {utcNow}
                    ORDER BY [ScheduledAt], [Id]
                    """)
                .ToListAsync(cancellationToken);
        }

        return dbContext.Campaigns
            .Where(c => c.Kind == CampaignKind.Broadcast && c.Status == CampaignStatus.Scheduled && c.ScheduledAt <= utcNow)
            .OrderBy(c => c.ScheduledAt)
            .ThenBy(c => c.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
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
