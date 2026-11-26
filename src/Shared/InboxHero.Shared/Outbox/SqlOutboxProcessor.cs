using Confluent.Kafka;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InboxHero.Shared.Outbox;

/// <summary>
/// Background service that polls unprocessed <see cref="OutboxMessage"/> rows from a
/// SQL Server-backed <see cref="DbContext"/> and publishes them to Kafka.
/// </summary>
/// <typeparam name="TContext">
/// A <see cref="DbContext"/> that implements <see cref="IOutboxDbContext"/>.
/// </typeparam>
public sealed class SqlOutboxProcessor<TContext>(
    IServiceProvider serviceProvider,
    IProducer<string, string> producer,
    ILogger<SqlOutboxProcessor<TContext>> logger,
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
            "SqlOutboxProcessor<{Context}> started (topic={Topic}, batch={Batch}, interval={Interval}ms)",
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
                logger.LogError(ex, "SqlOutboxProcessor<{Context}> error", typeof(TContext).Name);
            }

            await Task.Delay(pollingIntervalMs, stoppingToken);
        }
    }

    private async Task<int> ProcessBatchAsync(CancellationToken ct)
    {
        var successCount = await OutboxProcessorHelpers.ProcessBatchAsync<TContext>(
            serviceProvider,
            FetchUnprocessedBatchAsync,
            (messages, token) => Task.FromResult(PublishBatchWithFlush(
                messages is List<OutboxMessage> list
                    ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list)
                    : [.. messages],
                token)),
            ct);

        if (successCount > 0)
        {
            logger.LogInformation(
                "SqlOutboxProcessor<{Context}> published {Count} messages to {Topic}",
                typeof(TContext).Name, successCount, _topicName);
        }

        return successCount;
    }

    private Task<List<OutboxMessage>> FetchUnprocessedBatchAsync(TContext dbContext, CancellationToken ct) =>
        // Use a transaction + UPDLOCK so concurrent instances don't claim the same rows.
        Microsoft.EntityFrameworkCore.RelationalQueryableExtensions
            .FromSqlRaw(
                dbContext.OutboxMessages,
                """
                SELECT TOP({0}) *
                FROM OutboxMessages WITH (UPDLOCK, ROWLOCK, READPAST)
                WHERE Processed = 0
                ORDER BY OccurredOn
                """,
                batchSize)
            .AsTracking()
            .ToListAsync(ct);

    private HashSet<string> PublishBatchWithFlush(ReadOnlySpan<OutboxMessage> messages, CancellationToken ct)
    {
        var failed = new HashSet<string>();

        foreach (var message in messages)
        {
            ProduceMessage(message, failed);
        }

        producer.Flush(ct);
        return failed;
    }

    private void ProduceMessage(OutboxMessage message, HashSet<string> failed)
    {
        try
        {
            producer.Produce(
                _topicName,
                OutboxProcessorHelpers.BuildKafkaMessage(message),
                report =>
                {
                    if (report.Error.IsError)
                    {
                        logger.LogError(
                            "Kafka delivery failed for outbox (id={Id}): {Reason}",
                            message.Id, report.Error.Reason);
                        OutboxProcessorHelpers.RecordFailure(message, report.Error.Reason, failed);
                    }
                });
        }
        catch (ProduceException<string, string> ex)
        {
            logger.LogError(ex, "Failed enqueuing outbox message (id={Id}).", message.Id);
            OutboxProcessorHelpers.RecordFailure(message, ex.Error.Reason, failed);
        }
    }
}
