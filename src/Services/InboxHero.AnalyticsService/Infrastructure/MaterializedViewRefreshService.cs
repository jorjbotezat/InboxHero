namespace InboxHero.AnalyticsService.Infrastructure;

/// <summary>
/// Periodically refreshes PostgreSQL materialized views so dashboard queries
/// return near real-time aggregates. Uses CONCURRENTLY via IMaterializedViewRefresher
/// so reads are never blocked and overlapping replica ticks are skipped cleanly.
/// </summary>
public sealed class MaterializedViewRefreshService(
    IMaterializedViewRefresher refresher,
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
                await refresher.TryRefreshAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Failed to refresh materialized views");
            }

            await Task.Delay(RefreshInterval, stoppingToken);
        }
    }
}
