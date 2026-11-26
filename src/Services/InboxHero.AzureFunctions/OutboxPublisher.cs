using System.Diagnostics;
using System.Text.Json;

using Confluent.Kafka;

using InboxHero.AzureFunctions.Models;
using InboxHero.Shared.Contracts.Messaging;

using Microsoft.Extensions.Logging;

namespace InboxHero.AzureFunctions;

/// <summary>
/// Shared logic for Cosmos DB Change Feed → Kafka outbox processors.
/// Azure Function classes delegate to this after the trigger/output bindings are resolved.
/// </summary>
public static class OutboxPublisher
{
    public static List<OutboxMessageDocument> PublishBatch(
        IReadOnlyList<OutboxMessageDocument> changes,
        string topicName,
        IProducer<string, string> producer,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (changes is null || changes.Count == 0)
        {
            return [];
        }

        var inflight = new List<OutboxMessageDocument>();
        var failed = new HashSet<string>();

        foreach (var outbox in changes.Where(IsPublishable))
        {
            ProduceOutboxMessage(outbox, topicName, producer, logger, failed);
            inflight.Add(outbox);
        }

        producer.Flush(cancellationToken);

        return FinalizeBatchResults(inflight, failed, logger);
    }

    private static bool IsPublishable(OutboxMessageDocument? outbox) =>
        outbox is not null &&
        !outbox.Processed &&
        !string.IsNullOrWhiteSpace(outbox.Type) &&
        !string.IsNullOrWhiteSpace(outbox.Payload);

    private static void ProduceOutboxMessage(
        OutboxMessageDocument outbox,
        string topicName,
        IProducer<string, string> producer,
        ILogger logger,
        HashSet<string> failed)
    {
        var envelope = new OutboxEnvelope
        {
            Id = outbox.Id,
            Type = outbox.Type,
            Payload = outbox.Payload,
            TenantId = outbox.TenantId,
            OccurredOn = outbox.OccurredOn,
            CorrelationId = Activity.Current?.Id
        };

        var message = new Message<string, string>
        {
            Key = $"{outbox.TenantId}:{outbox.Id}",
            Value = JsonSerializer.Serialize(envelope)
        };

        try
        {
            producer.Produce(topicName, message, report =>
            {
                if (report.Error.IsError)
                {
                    logger.LogError(
                        "Kafka delivery failed for outbox (id={Id}): {Reason}",
                        outbox.Id, report.Error.Reason);
                    RecordFailure(outbox, report.Error.Reason, failed);
                }
            });
        }
        catch (ProduceException<string, string> ex)
        {
            logger.LogError(ex, "Failed enqueuing outbox message (id={Id}).", outbox.Id);
            RecordFailure(outbox, ex.Error.Reason, failed);
        }
    }

    private static void RecordFailure(OutboxMessageDocument outbox, string errorReason, HashSet<string> failed)
    {
        failed.Add(outbox.Id);
        outbox.Error = errorReason;
        outbox.RetryCount++;
    }

    private static List<OutboxMessageDocument> FinalizeBatchResults(
        List<OutboxMessageDocument> inflight,
        HashSet<string> failed,
        ILogger logger)
    {
        var toPersist = new List<OutboxMessageDocument>(inflight.Count);
        var now = DateTime.UtcNow;

        foreach (var outbox in inflight)
        {
            if (failed.Contains(outbox.Id))
            {
                toPersist.Add(outbox);
                continue;
            }

            outbox.Processed = true;
            outbox.ProcessedOn = now;
            outbox.Error = null;
            outbox.TimeToLive = OutboxMessageDocument.DefaultTtlSeconds;
            toPersist.Add(outbox);

            logger.LogInformation(
                "Published outbox to Kafka and marked processed (type={Type}, id={Id}).",
                outbox.Type, outbox.Id);
        }

        return toPersist;
    }
}
