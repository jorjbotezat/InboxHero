using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InboxHero.Shared.Outbox;

/// <summary>
/// Background service that periodically deletes processed <see cref="OutboxMessage"/> rows
/// older than <see cref="OutboxMessage.DefaultTtlSeconds"/> from a SQL Server-backed
/// <see cref="DbContext"/>.
/// </summary>
/// <typeparam name="TContext">
/// A <see cref="DbContext"/> that implements <see cref="IOutboxDbContext"/>.
/// </typeparam>
public sealed class SqlOutboxCleaner<TContext>(
    IServiceProvider serviceProvider,
    ILogger<SqlOutboxCleaner<TContext>> logger,
    TimeSpan? cleanupInterval = null) : BackgroundService
    where TContext : DbContext, IOutboxDbContext
{
    private static readonly TimeSpan DefaultCleanupInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(OutboxMessage.DefaultTtlSeconds);

    private readonly TimeSpan _cleanupInterval = cleanupInterval ?? DefaultCleanupInterval;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "SqlOutboxCleaner<{Context}> started (ttl={TtlDays}d, interval={Interval})",
            typeof(TContext).Name, Ttl.TotalDays, _cleanupInterval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var deleted = await PurgeAsync(stoppingToken);

                if (deleted > 0)
                {
                    logger.LogInformation(
                        "SqlOutboxCleaner<{Context}> deleted {Count} expired outbox messages",
                        typeof(TContext).Name, deleted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "SqlOutboxCleaner<{Context}> error", typeof(TContext).Name);
            }

            await Task.Delay(_cleanupInterval, stoppingToken);
        }
    }

    private async Task<int> PurgeAsync(CancellationToken ct)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TContext>();

        var cutoff = DateTime.UtcNow - Ttl;

        return await dbContext.OutboxMessages
            .Where(m => m.Processed && m.ProcessedOn != null && m.ProcessedOn < cutoff)
            .ExecuteDeleteAsync(ct);
    }
}
