namespace InboxHero.AnalyticsService.Infrastructure;

public interface IMaterializedViewRefresher
{
    Task<bool> TryRefreshAsync(CancellationToken cancellationToken);

    Task RefreshAsync(CancellationToken cancellationToken);
}
