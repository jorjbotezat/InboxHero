using Confluent.Kafka;

using Microsoft.EntityFrameworkCore;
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
    int pollingIntervalMs = 5_000)
    : RelationalOutboxProcessorBase<TContext>(
        serviceProvider, producer, logger, topicName, batchSize, pollingIntervalMs)
    where TContext : DbContext, IOutboxDbContext
{
    protected override string ProcessorName => nameof(NpgsqlOutboxProcessor<TContext>);

    protected override Task<List<OutboxMessage>> FetchUnprocessedBatchAsync(TContext dbContext, CancellationToken ct) =>
        // FOR UPDATE SKIP LOCKED ensures concurrent instances skip rows already locked by another.
        RelationalQueryableExtensions
            .FromSqlRaw(
                dbContext.OutboxMessages,
                """
                SELECT * FROM "OutboxMessages"
                WHERE "Processed" = false
                ORDER BY "OccurredOn"
                LIMIT {0}
                FOR UPDATE SKIP LOCKED
                """,
                BatchSize)
            .AsTracking()
            .ToListAsync(ct);

    protected override async Task<HashSet<string>> PublishBatchAsync(
        IReadOnlyList<OutboxMessage> messages,
        CancellationToken ct)
    {
        var failed = new HashSet<string>();

        foreach (var message in messages)
        {
            try
            {
                await Producer.ProduceAsync(
                    TopicName,
                    OutboxProcessorHelpers.BuildKafkaMessage(message),
                    ct);
            }
            catch (ProduceException<string, string> ex)
            {
                Logger.LogError(ex, "Kafka delivery failed for outbox (id={Id}): {Reason}",
                    message.Id, ex.Error.Reason);
                OutboxProcessorHelpers.RecordFailure(message, ex.Error.Reason, failed);
            }
        }

        return failed;
    }
}
