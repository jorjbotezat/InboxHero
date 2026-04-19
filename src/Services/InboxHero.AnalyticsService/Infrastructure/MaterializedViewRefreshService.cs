namespace InboxHero.AnalyticsService.Infrastructure;

/// <summary>
/// Periodically refreshes PostgreSQL materialized views so dashboard queries
/// return near real-time aggregates. Uses CONCURRENTLY so reads are never blocked.
/// </summary>
public sealed class MaterializedViewRefreshService(
    IServiceScopeFactory scopeFactory,
    ILogger<MaterializedViewRefreshService> logger) : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(RefreshInterval, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();

                var sw = System.Diagnostics.Stopwatch.StartNew();

                await db.Database.ExecuteSqlRawAsync(
                    """REFRESH MATERIALIZED VIEW CONCURRENTLY "mv_campaign_summaries" """,
                    stoppingToken);

                await db.Database.ExecuteSqlRawAsync(
                    """REFRESH MATERIALIZED VIEW CONCURRENTLY "mv_campaign_link_summaries" """,
                    stoppingToken);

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
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Failed to refresh materialized views");
            }

            await Task.Delay(RefreshInterval, stoppingToken);
        }
    }
}
