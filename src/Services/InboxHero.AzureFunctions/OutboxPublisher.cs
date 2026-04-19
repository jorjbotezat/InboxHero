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
        var toPersist = new List<OutboxMessageDocument>();
        if (changes is null || changes.Count == 0)
        {
            return toPersist;
        }

        var inflight = new List<OutboxMessageDocument>();
        var failed = new HashSet<string>();

        foreach (var outbox in changes)
        {
            if (outbox is null || string.IsNullOrWhiteSpace(outbox.Type) || string.IsNullOrWhiteSpace(outbox.Payload))
            {
                continue;
            }

            if (outbox.Processed)
            {
                continue;
            }

            var envelope = new OutboxEnvelope
            {
                Id = outbox.Id,
                Type = outbox.Type,
                Payload = outbox.Payload,
                TenantId = outbox.TenantId,
                OccurredOn = outbox.OccurredOn,
                CorrelationId = Activity.Current?.Id
            };

            var kafkaValue = JsonSerializer.Serialize(envelope);
            var key = $"{outbox.TenantId}:{outbox.Id}";

            try
            {
                producer.Produce(
                    topicName,
                    new Message<string, string> { Key = key, Value = kafkaValue },
                    report =>
                    {
                        if (report.Error.IsError)
                        {
                            logger.LogError(
                                "Kafka delivery failed for outbox (id={Id}): {Reason}",
                                outbox.Id, report.Error.Reason);
                            failed.Add(outbox.Id);
                            outbox.Error = report.Error.Reason;
                            outbox.RetryCount++;
                        }
                    });

                inflight.Add(outbox);
            }
            catch (ProduceException<string, string> ex)
            {
                logger.LogError(ex, "Failed enqueuing outbox message (id={Id}).", outbox.Id);
                outbox.Error = ex.Error.Reason;
                outbox.RetryCount++;
                failed.Add(outbox.Id);
                inflight.Add(outbox);
            }
        }

        producer.Flush(cancellationToken);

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
