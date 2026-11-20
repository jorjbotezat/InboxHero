using System.Data;
using System.Data.Common;
using System.Diagnostics;

namespace InboxHero.AnalyticsService.Infrastructure;

public sealed class MaterializedViewRefresher(
    IServiceScopeFactory scopeFactory,
    ILogger<MaterializedViewRefresher> logger) : IMaterializedViewRefresher, IDisposable
{
    private const long AdvisoryLockKey = 7428193645129041L;
    private const int RefreshCommandTimeoutSeconds = 120;
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LockAcquireTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LockReleaseTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LockPollDelay = TimeSpan.FromMilliseconds(150);

    private readonly SemaphoreSlim _localLock = new(1, 1);
    private long _lastRefreshUtcTicks;

    public async Task<bool> TryRefreshAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();

        if (!db.Database.IsNpgsql())
        {
            return await TryRefreshInProcessAsync(cancellationToken);
        }

        return await RefreshWithAdvisoryLockAsync(db, waitForLock: false, cancellationToken);
    }

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (IsWithinCooldown())
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();

        if (!db.Database.IsNpgsql())
        {
            await RefreshInProcessAsync(cancellationToken);
            return;
        }

        await RefreshWithAdvisoryLockAsync(db, waitForLock: true, cancellationToken);
    }

    public void Dispose() => _localLock.Dispose();

    private async Task<bool> TryRefreshInProcessAsync(CancellationToken cancellationToken)
    {
        if (!await _localLock.WaitAsync(0, cancellationToken))
        {
            return false;
        }

        try
        {
            UpdateLastRefreshTimestamp();
            return true;
        }
        finally
        {
            _localLock.Release();
        }
    }

    private async Task RefreshInProcessAsync(CancellationToken cancellationToken)
    {
        await _localLock.WaitAsync(cancellationToken);
        try
        {
            UpdateLastRefreshTimestamp();
        }
        finally
        {
            _localLock.Release();
        }
    }

    private async Task<bool> RefreshWithAdvisoryLockAsync(
        AnalyticsDbContext db,
        bool waitForLock,
        CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync(cancellationToken);
        }

        var lockAcquired = false;
        try
        {
            lockAcquired = await AcquireAdvisoryLockAsync(connection, waitForLock, cancellationToken);
            if (!lockAcquired || (waitForLock && IsWithinCooldown()))
            {
                return false;
            }

            await ExecuteRefreshStatementsAsync(connection, cancellationToken);
            UpdateLastRefreshTimestamp();
            return true;
        }
        finally
        {
            if (lockAcquired)
            {
                await ReleaseAdvisoryLockAsync(connection);
            }

            if (openedHere && connection.State == ConnectionState.Open)
            {
                await connection.CloseAsync();
            }
        }
    }

    private async Task<bool> AcquireAdvisoryLockAsync(
        DbConnection connection,
        bool waitForLock,
        CancellationToken cancellationToken)
    {
        if (!waitForLock)
        {
            return await TryAcquireAdvisoryLockOnceAsync(connection, cancellationToken);
        }

        var deadline = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * LockAcquireTimeout.TotalSeconds);
        while (true)
        {
            if (await TryAcquireAdvisoryLockOnceAsync(connection, cancellationToken))
            {
                return true;
            }

            if (Stopwatch.GetTimestamp() >= deadline)
            {
                logger.LogDebug("Timed out waiting for PostgreSQL advisory lock for materialized view refresh");
                return false;
            }

            await Task.Delay(LockPollDelay, cancellationToken);
        }
    }

    private static async Task<bool> TryAcquireAdvisoryLockOnceAsync(
        DbConnection connection,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT pg_try_advisory_lock(@lockKey)";
        AddLockKeyParameter(cmd);
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return result is true;
    }

    private async Task ReleaseAdvisoryLockAsync(DbConnection connection)
    {
        if (connection.State != ConnectionState.Open)
        {
            return;
        }

        try
        {
            using var unlockCts = new CancellationTokenSource(LockReleaseTimeout);
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT pg_advisory_unlock(@lockKey)";
            AddLockKeyParameter(cmd);
            await cmd.ExecuteScalarAsync(unlockCts.Token);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to release PostgreSQL advisory lock for materialized view refresh");
        }
    }

    private async Task ExecuteRefreshStatementsAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();

        await ExecuteNonQueryAsync(connection, """REFRESH MATERIALIZED VIEW CONCURRENTLY "mv_campaign_summaries" """, cancellationToken);
        await ExecuteNonQueryAsync(connection, """REFRESH MATERIALIZED VIEW CONCURRENTLY "mv_campaign_link_summaries" """, cancellationToken);

        sw.Stop();
        if (sw.Elapsed.TotalSeconds > 5)
        {
            logger.LogWarning("Materialized view refresh took {ElapsedMs}ms — consider tuning query or index coverage", sw.ElapsedMilliseconds);
        }
        else
        {
            logger.LogDebug("Materialized views refreshed in {ElapsedMs}ms", sw.ElapsedMilliseconds);
        }
    }

    private static async Task ExecuteNonQueryAsync(DbConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = RefreshCommandTimeoutSeconds;
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void AddLockKeyParameter(DbCommand cmd)
    {
        var param = cmd.CreateParameter();
        param.ParameterName = "@lockKey";
        param.Value = AdvisoryLockKey;
        cmd.Parameters.Add(param);
    }

    private bool IsWithinCooldown()
    {
        var lastTicks = Interlocked.Read(ref _lastRefreshUtcTicks);
        return lastTicks > 0 && (DateTimeOffset.UtcNow.UtcTicks - lastTicks) < Cooldown.Ticks;
    }

    private void UpdateLastRefreshTimestamp() =>
        Interlocked.Exchange(ref _lastRefreshUtcTicks, DateTimeOffset.UtcNow.UtcTicks);
}
