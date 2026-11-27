using System.Runtime.InteropServices;

using Confluent.Kafka;

using Microsoft.EntityFrameworkCore;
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
    int pollingIntervalMs = 5_000)
    : RelationalOutboxProcessorBase<TContext>(
        serviceProvider, producer, logger, topicName, batchSize, pollingIntervalMs)
    where TContext : DbContext, IOutboxDbContext
{
    protected override string ProcessorName => nameof(SqlOutboxProcessor<TContext>);

    protected override Task<List<OutboxMessage>> FetchUnprocessedBatchAsync(TContext dbContext, CancellationToken ct) =>
        // Use a transaction + UPDLOCK so concurrent instances don't claim the same rows.
        RelationalQueryableExtensions
            .FromSqlRaw(
                dbContext.OutboxMessages,
                """
                SELECT TOP({0}) *
                FROM OutboxMessages WITH (UPDLOCK, ROWLOCK, READPAST)
                WHERE Processed = 0
                ORDER BY OccurredOn
                """,
                BatchSize)
            .AsTracking()
            .ToListAsync(ct);

    protected override Task<HashSet<string>> PublishBatchAsync(
        IReadOnlyList<OutboxMessage> messages,
        CancellationToken ct) =>
        Task.FromResult(PublishBatchWithFlush(
            messages is List<OutboxMessage> list
                ? CollectionsMarshal.AsSpan(list)
                : [.. messages],
            ct));

    private HashSet<string> PublishBatchWithFlush(ReadOnlySpan<OutboxMessage> messages, CancellationToken ct)
    {
        var failed = new HashSet<string>();

        foreach (var message in messages)
        {
            ProduceMessage(message, failed);
        }

        Producer.Flush(ct);
        return failed;
    }

    private void ProduceMessage(OutboxMessage message, HashSet<string> failed)
    {
        try
        {
            Producer.Produce(
                TopicName,
                OutboxProcessorHelpers.BuildKafkaMessage(message),
                report =>
                {
                    if (report.Error.IsError)
                    {
                        Logger.LogError(
                            "Kafka delivery failed for outbox (id={Id}): {Reason}",
                            message.Id, report.Error.Reason);
                        OutboxProcessorHelpers.RecordFailure(message, report.Error.Reason, failed);
                    }
                });
        }
        catch (ProduceException<string, string> ex)
        {
            Logger.LogError(ex, "Failed enqueuing outbox message (id={Id}).", message.Id);
            OutboxProcessorHelpers.RecordFailure(message, ex.Error.Reason, failed);
        }
    }
}
