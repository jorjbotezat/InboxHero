using Confluent.Kafka;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InboxHero.Shared.Outbox;

/// <summary>
/// Base background service that polls unprocessed <see cref="OutboxMessage"/> rows from a
/// relational <see cref="DbContext"/> and publishes them to Kafka.
/// </summary>
/// <typeparam name="TContext">
/// A <see cref="DbContext"/> that implements <see cref="IOutboxDbContext"/>.
/// </typeparam>
public abstract class RelationalOutboxProcessorBase<TContext>(
    IServiceProvider serviceProvider,
    IProducer<string, string> producer,
    ILogger logger,
    string topicName,
    int batchSize = 50,
    int pollingIntervalMs = 5_000) : BackgroundService
    where TContext : DbContext, IOutboxDbContext
{
    protected IProducer<string, string> Producer { get; } = producer;

    protected ILogger Logger { get; } = logger;

    protected string TopicName { get; } = string.IsNullOrWhiteSpace(topicName)
        ? throw new ArgumentException("Topic name must be provided.", nameof(topicName))
        : topicName;

    protected int BatchSize { get; } = batchSize;

    protected abstract string ProcessorName { get; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Logger.LogInformation(
            "{Processor}<{Context}> started (topic={Topic}, batch={Batch}, interval={Interval}ms)",
            ProcessorName, typeof(TContext).Name, TopicName, BatchSize, pollingIntervalMs);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await ProcessBatchAsync(stoppingToken);

                // If we published a full batch, immediately check for more.
                if (published >= BatchSize)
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
                Logger.LogError(ex, "{Processor}<{Context}> error", ProcessorName, typeof(TContext).Name);
            }

            await Task.Delay(pollingIntervalMs, stoppingToken);
        }
    }

    protected abstract Task<List<OutboxMessage>> FetchUnprocessedBatchAsync(TContext dbContext, CancellationToken ct);

    protected abstract Task<HashSet<string>> PublishBatchAsync(
        IReadOnlyList<OutboxMessage> messages,
        CancellationToken ct);

    private async Task<int> ProcessBatchAsync(CancellationToken ct)
    {
        var successCount = await OutboxProcessorHelpers.ProcessBatchAsync<TContext>(
            serviceProvider,
            FetchUnprocessedBatchAsync,
            PublishBatchAsync,
            ct);

        if (successCount > 0)
        {
            Logger.LogInformation(
                "{Processor}<{Context}> published {Count} messages to {Topic}",
                ProcessorName, typeof(TContext).Name, successCount, TopicName);
        }

        return successCount;
    }
}
