using System.Diagnostics;
using System.Text.Json;

using Confluent.Kafka;

using InboxHero.Shared.Contracts.Messaging;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
                    continue;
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
        await using var scope = serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TContext>();

        // FOR UPDATE SKIP LOCKED ensures concurrent instances skip rows already locked by another.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

        var messages = await Microsoft.EntityFrameworkCore.RelationalQueryableExtensions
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

        if (messages.Count == 0)
        {
            await transaction.CommitAsync(ct);
            return 0;
        }

        var failed = new HashSet<string>();

        foreach (var message in messages)
        {
            var envelope = new OutboxEnvelope
            {
                Id = message.Id,
                Type = message.Type,
                Payload = message.Payload,
                TenantId = message.TenantId,
                OccurredOn = message.OccurredOn,
                CorrelationId = Activity.Current?.Id
            };

            try
            {
                producer.Produce(
                    _topicName,
                    new Message<string, string>
                    {
                        Key = $"{message.TenantId}:{message.Id}",
                        Value = JsonSerializer.Serialize(envelope)
                    },
                    report =>
                    {
                        if (report.Error.IsError)
                        {
                            logger.LogError(
                                "Kafka delivery failed for outbox (id={Id}): {Reason}",
                                message.Id, report.Error.Reason);
                            failed.Add(message.Id);
                            message.Error = report.Error.Reason;
                            message.RetryCount++;
                        }
                    });
            }
            catch (ProduceException<string, string> ex)
            {
                logger.LogError(ex, "Failed enqueuing outbox message (id={Id}).", message.Id);
                failed.Add(message.Id);
                message.Error = ex.Error.Reason;
                message.RetryCount++;
            }
        }

        producer.Flush(ct);

        var now = DateTime.UtcNow;
        foreach (var message in messages)
        {
            if (failed.Contains(message.Id))
                continue;

            message.Processed = true;
            message.ProcessedOn = now;
            message.Error = null;
        }

        await dbContext.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var successCount = messages.Count - failed.Count;
        logger.LogInformation(
            "NpgsqlOutboxProcessor<{Context}> published {Count} messages to {Topic}",
            typeof(TContext).Name, successCount, _topicName);

        return successCount;
    }
}
