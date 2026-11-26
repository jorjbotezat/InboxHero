using Confluent.Kafka;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InboxHero.Shared.Outbox;

/// <summary>
/// Background service that polls unprocessed <see cref="OutboxMessage"/> rows from a
/// PostgreSQL-backed <see cref="DbContext"/> and publishes them to Kafka.
/// Uses <c>FOR UPDATE SKIP LOCKED</c> so concurrent instances never claim the same rows.
/// </summary>
/// <typeparam name="TContext">
/// A <see cref="DbContext"/> that implements <see cref="IOutboxDbContext"/>.
/// </typeparam>
public sealed class NpgsqlOutboxProcessor<TContext>(
    IServiceProvider serviceProvider,
    IProducer<string, string> producer,
    ILogger<NpgsqlOutboxProcessor<TContext>> logger,
    string topicName,
    int batchSize = 50,
    int pollingIntervalMs = 5_000) : BackgroundService
    where TContext : DbContext, IOutboxDbContext
{
    private readonly string _topicName = string.IsNullOrWhiteSpace(topicName)
        ? throw new ArgumentException("Topic name must be provided.", nameof(topicName))
        : topicName;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "NpgsqlOutboxProcessor<{Context}> started (topic={Topic}, batch={Batch}, interval={Interval}ms)",
            typeof(TContext).Name, _topicName, batchSize, pollingIntervalMs);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await ProcessBatchAsync(stoppingToken);

                // If we published a full batch, immediately check for more.
                if (published >= batchSize)
                {
                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "NpgsqlOutboxProcessor<{Context}> error", typeof(TContext).Name);
            }

            await Task.Delay(pollingIntervalMs, stoppingToken);
        }
    }

    private async Task<int> ProcessBatchAsync(CancellationToken ct)
    {
        var successCount = await OutboxProcessorHelpers.ProcessBatchAsync<TContext>(
            serviceProvider,
            FetchUnprocessedBatchAsync,
            PublishBatchAsync,
            ct);

        if (successCount > 0)
        {
            logger.LogInformation(
                "NpgsqlOutboxProcessor<{Context}> published {Count} messages to {Topic}",
                typeof(TContext).Name, successCount, _topicName);
        }

        return successCount;
    }

    private Task<List<OutboxMessage>> FetchUnprocessedBatchAsync(TContext dbContext, CancellationToken ct) =>
        // FOR UPDATE SKIP LOCKED ensures concurrent instances skip rows already locked by another.
        Microsoft.EntityFrameworkCore.RelationalQueryableExtensions
            .FromSqlRaw(
                dbContext.OutboxMessages,
                """
                SELECT * FROM "OutboxMessages"
                WHERE "Processed" = false
                ORDER BY "OccurredOn"
                LIMIT {0}
                FOR UPDATE SKIP LOCKED
                """,
                batchSize)
            .AsTracking()
            .ToListAsync(ct);

    private async Task<HashSet<string>> PublishBatchAsync(
        IReadOnlyList<OutboxMessage> messages,
        CancellationToken ct)
    {
        var failed = new HashSet<string>();

        foreach (var message in messages)
        {
            try
            {
                await producer.ProduceAsync(
                    _topicName,
                    OutboxProcessorHelpers.BuildKafkaMessage(message),
                    ct);
            }
            catch (ProduceException<string, string> ex)
            {
                logger.LogError(ex, "Kafka delivery failed for outbox (id={Id}): {Reason}",
                    message.Id, ex.Error.Reason);
                OutboxProcessorHelpers.RecordFailure(message, ex.Error.Reason, failed);
            }
        }

        return failed;
    }
}
