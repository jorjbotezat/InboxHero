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
/// <para>
/// Uses a two-phase approach to minimise DB lock contention:
/// <list type="number">
///   <item>Claim rows by setting a short-lived <see cref="OutboxMessage.ProcessingLeaseExpiresAt"/>
///         and committing immediately, so the <c>FOR UPDATE SKIP LOCKED</c> row locks are released
///         before any Kafka I/O begins.</item>
///   <item>Publish the claimed messages to Kafka (no DB transaction held).</item>
///   <item>Mark each row as processed (or record the failure) in a second, lightweight transaction.</item>
/// </list>
/// </para>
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
    int pollingIntervalMs = 5_000,
    int leaseDurationSeconds = 30) : BackgroundService
    where TContext : DbContext, IOutboxDbContext
{
    private readonly string _topicName = string.IsNullOrWhiteSpace(topicName)
        ? throw new ArgumentException("Topic name must be provided.", nameof(topicName))
        : topicName;

    private readonly TimeSpan _leaseDuration = TimeSpan.FromSeconds(leaseDurationSeconds);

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
        // Phase 1 – Claim rows.
        // Select unprocessed rows that have no active lease, stamp a short-lived lease on them,
        // and commit immediately. The FOR UPDATE SKIP LOCKED row locks are held only for the
        // duration of this lightweight claim transaction, not for the Kafka publish.
        List<OutboxMessage> messages;

        {
            await using var claimScope = serviceProvider.CreateAsyncScope();
            var claimCtx = claimScope.ServiceProvider.GetRequiredService<TContext>();
            await using var claimTx = await claimCtx.Database.BeginTransactionAsync(ct);

            messages = await Microsoft.EntityFrameworkCore.RelationalQueryableExtensions
                .FromSqlRaw(
                    claimCtx.OutboxMessages,
                    """
                    SELECT * FROM "OutboxMessages"
                    WHERE "Processed" = false
                      AND ("ProcessingLeaseExpiresAt" IS NULL OR "ProcessingLeaseExpiresAt" <= now())
                    ORDER BY "OccurredOn"
                    LIMIT {0}
                    FOR UPDATE SKIP LOCKED
                    """,
                    batchSize)
                .AsTracking()
                .ToListAsync(ct);

            if (messages.Count == 0)
            {
                await claimTx.CommitAsync(ct);
                return 0;
            }

            // Calculate the lease expiry after acquiring the rows to give the full lease
            // duration from the point of claim rather than from when the method started.
            var leaseExpiry = DateTime.UtcNow.Add(_leaseDuration);
            foreach (var message in messages)
                message.ProcessingLeaseExpiresAt = leaseExpiry;

            await claimCtx.SaveChangesAsync(ct);
            await claimTx.CommitAsync(ct); // Commit immediately – no Kafka I/O inside this transaction.
        }

        // Phase 2 – Publish to Kafka.
        // No DB connection or transaction is held here, so Kafka back-pressure cannot block DB locks.
        var failed = new Dictionary<string, string>();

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
                await producer.ProduceAsync(
                    _topicName,
                    new Message<string, string>
                    {
                        Key = $"{message.TenantId}:{message.Id}",
                        Value = JsonSerializer.Serialize(envelope)
                    },
                    ct);
            }
            catch (ProduceException<string, string> ex)
            {
                logger.LogError(ex, "Kafka delivery failed for outbox (id={Id}): {Reason}",
                    message.Id, ex.Error.Reason);
                failed[message.Id] = ex.Error.Reason;
            }
        }

        // Phase 3 – Mark rows processed or release their lease on failure.
        // Uses ExecuteUpdateAsync to avoid loading entities into a new tracking context.
        {
            await using var markScope = serviceProvider.CreateAsyncScope();
            var markCtx = markScope.ServiceProvider.GetRequiredService<TContext>();

            var now = DateTime.UtcNow;
            var successIds = messages
                .Where(m => !failed.ContainsKey(m.Id))
                .Select(m => m.Id)
                .ToList();

            if (successIds.Count > 0)
            {
                await markCtx.OutboxMessages
                    .Where(m => successIds.Contains(m.Id))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(m => m.Processed, true)
                        .SetProperty(m => m.ProcessedOn, now)
                        .SetProperty(m => m.Error, (string?)null)
                        .SetProperty(m => m.ProcessingLeaseExpiresAt, (DateTime?)null),
                        ct);
            }

            var failedIds = failed.Keys.ToList();
            if (failedIds.Count > 0)
            {
                // Batch: increment RetryCount and release the lease for all failed rows.
                await markCtx.OutboxMessages
                    .Where(m => failedIds.Contains(m.Id))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(m => m.RetryCount, m => m.RetryCount + 1)
                        .SetProperty(m => m.ProcessingLeaseExpiresAt, (DateTime?)null),
                        ct);

                // Individual: record each row's error message (values differ per row).
                foreach (var (id, error) in failed)
                {
                    await markCtx.OutboxMessages
                        .Where(m => m.Id == id)
                        .ExecuteUpdateAsync(s => s.SetProperty(m => m.Error, error), ct);
                }
            }
        }

        var successCount = messages.Count - failed.Count;
        logger.LogInformation(
            "NpgsqlOutboxProcessor<{Context}> published {Count} messages to {Topic}",
            typeof(TContext).Name, successCount, _topicName);

        return successCount;
    }
}
