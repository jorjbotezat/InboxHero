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
/// SQL Server-backed <see cref="DbContext"/> and publishes them to Kafka.
/// </summary>
/// <typeparam name="TContext">
/// A <see cref="DbContext"/> that implements <see cref="IOutboxDbContext"/>.
/// </typeparam>
public sealed class SqlOutboxProcessor<TContext> : BackgroundService
    where TContext : DbContext, IOutboxDbContext
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IProducer<string, string> _producer;
    private readonly ILogger<SqlOutboxProcessor<TContext>> _logger;
    private readonly string _topicName;
    private readonly Func<OutboxMessage, string> _topicResolver;
    private readonly int _batchSize;
    private readonly int _pollingIntervalMs;

    public SqlOutboxProcessor(
        IServiceProvider serviceProvider,
        IProducer<string, string> producer,
        ILogger<SqlOutboxProcessor<TContext>> logger,
        string topicName,
        Func<OutboxMessage, string>? topicResolver = null,
        int batchSize = 50,
        int pollingIntervalMs = 5_000)
    {
        _serviceProvider = serviceProvider;
        _producer = producer;
        _logger = logger;
        _topicName = string.IsNullOrWhiteSpace(topicName)
            ? throw new ArgumentException("Topic name must be provided.", nameof(topicName))
            : topicName;
        _topicResolver = topicResolver ?? (_ => _topicName);
        _batchSize = batchSize;
        _pollingIntervalMs = pollingIntervalMs;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "SqlOutboxProcessor<{Context}> started (topic={Topic}, batch={Batch}, interval={Interval}ms)",
            typeof(TContext).Name, _topicName, _batchSize, _pollingIntervalMs);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await ProcessBatchAsync(stoppingToken);
                if (published >= _batchSize)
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
                _logger.LogError(ex, "SqlOutboxProcessor<{Context}> error", typeof(TContext).Name);
            }

            await Task.Delay(_pollingIntervalMs, stoppingToken);
        }
    }

    private async Task<int> ProcessBatchAsync(CancellationToken ct)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TContext>();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

        var messages = await Microsoft.EntityFrameworkCore.RelationalQueryableExtensions
            .FromSqlRaw(
                dbContext.OutboxMessages,
                """
                SELECT TOP({0}) *
                FROM OutboxMessages WITH (UPDLOCK, ROWLOCK, READPAST)
                WHERE Processed = 0
                ORDER BY OccurredOn
                """,
                _batchSize)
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
            var destinationTopic = _topicResolver(message);
            if (string.IsNullOrWhiteSpace(destinationTopic))
            {
                throw new InvalidOperationException($"Resolved topic is invalid for outbox message {message.Id}.");
            }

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
                _producer.Produce(
                    destinationTopic,
                    new Message<string, string>
                    {
                        Key = $"{message.TenantId}:{message.Id}",
                        Value = JsonSerializer.Serialize(envelope)
                    },
                    report =>
                    {
                        if (report.Error.IsError)
                        {
                            _logger.LogError(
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
                _logger.LogError(ex, "Failed enqueuing outbox message (id={Id}).", message.Id);
                failed.Add(message.Id);
                message.Error = ex.Error.Reason;
                message.RetryCount++;
            }
        }

        _producer.Flush(ct);

        var now = DateTime.UtcNow;
        foreach (var message in messages)
        {
            if (failed.Contains(message.Id))
            {
                continue;
            }

            message.Processed = true;
            message.ProcessedOn = now;
            message.Error = null;
        }

        await dbContext.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var successCount = messages.Count - failed.Count;
        _logger.LogInformation(
            "SqlOutboxProcessor<{Context}> published {Count} messages",
            typeof(TContext).Name, successCount);

        return successCount;
    }
}
