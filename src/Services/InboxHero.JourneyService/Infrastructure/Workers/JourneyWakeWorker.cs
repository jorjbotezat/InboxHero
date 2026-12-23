namespace InboxHero.JourneyService.Infrastructure.Workers;

public sealed class JourneyWakeWorker(
    IServiceScopeFactory scopeFactory,
    JourneyMetrics metrics,
    ILogger<JourneyWakeWorker> logger,
    TimeSpan pollingInterval,
    int batchSize) : BackgroundService
{
    private const int DefaultBatchSize = 100;
    private static readonly TimeSpan DefaultPollingInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);

    [ActivatorUtilitiesConstructor]
    public JourneyWakeWorker(
        IServiceScopeFactory scopeFactory,
        JourneyMetrics metrics,
        ILogger<JourneyWakeWorker> logger)
        : this(scopeFactory, metrics, logger, DefaultPollingInterval, DefaultBatchSize)
    {
    }

    public async Task<int> ProcessDueBatchAsync(CancellationToken cancellationToken)
    {
        using var claimScope = scopeFactory.CreateScope();
        var claimDb = claimScope.ServiceProvider.GetRequiredService<JourneyDbContext>();
        var utcNow = DateTime.UtcNow;

        var claimedIds = await ClaimDueEnrollmentIdsAsync(claimDb, utcNow, cancellationToken);
        if (claimedIds.Count == 0)
        {
            return 0;
        }

        foreach (var enrollmentId in claimedIds)
        {
            try
            {
                using var processScope = scopeFactory.CreateScope();
                var db = processScope.ServiceProvider.GetRequiredService<JourneyDbContext>();
                var runner = processScope.ServiceProvider.GetRequiredService<IJourneyEnrollmentRunner>();

                var enrollment = await db.JourneyEnrollments
                    .FirstOrDefaultAsync(e => e.Id == enrollmentId, cancellationToken);
                if (enrollment is not null && !enrollment.IsTerminal)
                {
                    await runner.ProcessDueEnrollmentAsync(enrollment, cancellationToken);
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Error processing claimed JourneyEnrollment {EnrollmentId}", enrollmentId);
            }
        }

        return claimedIds.Count;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(pollingInterval);
        do
        {
            await DrainDueBatchesAsync(stoppingToken);
        }
        while (!stoppingToken.IsCancellationRequested && await WaitNextTickSafeAsync(timer, stoppingToken));
    }

    private async Task DrainDueBatchesAsync(CancellationToken stoppingToken)
    {
        try
        {
            int claimed;
            do
            {
                claimed = await ProcessDueBatchAsync(stoppingToken);
            }
            while (claimed >= batchSize && !stoppingToken.IsCancellationRequested);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "JourneyWakeWorker batch drain failed");
        }
    }

    private static async Task<bool> WaitNextTickSafeAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task<List<Guid>> ClaimDueEnrollmentIdsAsync(
        JourneyDbContext dbContext,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var due = await LoadDueEnrollmentsAsync(dbContext, utcNow, cancellationToken);
        if (due.Count == 0)
        {
            return [];
        }

        foreach (var enrollment in due)
        {
            if (enrollment.Status == JourneyEnrollmentStatus.Processing)
            {
                metrics.RecordOrphanedLeaseReclaimed();
            }

            enrollment.AcquireLease(utcNow, LeaseDuration);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return [.. due.Select(e => e.Id)];
    }

    private Task<List<JourneyEnrollment>> LoadDueEnrollmentsAsync(
        JourneyDbContext dbContext,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.IsRelational())
        {
            var waiting = (int)JourneyEnrollmentStatus.Waiting;
            var awaiting = (int)JourneyEnrollmentStatus.AwaitingEmailDispatch;
            var processing = (int)JourneyEnrollmentStatus.Processing;

            return RelationalQueryableExtensions.FromSql(
                    dbContext.JourneyEnrollments,
                    $"""
                    SELECT TOP ({batchSize}) *
                    FROM [JourneyEnrollments] WITH (UPDLOCK, ROWLOCK, READPAST)
                    WHERE ([Status] IN ({waiting}, {awaiting}) AND [NextWakeAtUtc] <= {utcNow})
                       OR ([Status] = {processing} AND [LeaseExpiresAtUtc] <= {utcNow})
                    ORDER BY [NextWakeAtUtc], [LeaseExpiresAtUtc], [Id]
                    """)
                .ToListAsync(cancellationToken);
        }

        return dbContext.JourneyEnrollments
            .Where(e =>
                ((e.Status == JourneyEnrollmentStatus.Waiting || e.Status == JourneyEnrollmentStatus.AwaitingEmailDispatch) &&
                 e.NextWakeAtUtc <= utcNow) ||
                (e.Status == JourneyEnrollmentStatus.Processing && e.LeaseExpiresAtUtc <= utcNow))
            .OrderBy(e => e.NextWakeAtUtc)
            .ThenBy(e => e.LeaseExpiresAtUtc)
            .ThenBy(e => e.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }
}
