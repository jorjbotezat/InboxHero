using System.Text.Json;

using Confluent.Kafka;

using InboxHero.Shared.Outbox;

using MediatR;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InboxHero.Shared.Kafka;

public sealed class KafkaOutboxEventsHandler(
    ILogger<KafkaOutboxEventsHandler> logger,
    IConsumer<string, string> consumer,
    IMediator mediator,
    OutboxEventTypeResolver eventTypeResolver,
    string topicName) : BackgroundService
{
    private readonly string _topicName = !string.IsNullOrWhiteSpace(topicName)
        ? topicName
        : throw new ArgumentException("Topic name must be provided.", nameof(topicName));

    private const int PollTimeoutMs = 250;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        return Task.Factory.StartNew(
            () => RunAsync(stoppingToken),
            stoppingToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();
    }

    private async Task RunAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeMessages(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Kafka consumer failed; retrying in 5 seconds…");
                try { consumer.Unsubscribe(); } catch { /* ignore */ }
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ConsumeMessages(CancellationToken stoppingToken)
    {
        consumer.Subscribe(_topicName);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var cr = consumer.Consume(TimeSpan.FromMilliseconds(PollTimeoutMs));
                    if (cr is null || cr.IsPartitionEOF)
                        continue;

                    await HandleMessageAsync(cr, stoppingToken);
                }
                catch (ConsumeException ex)
                {
                    logger.LogError(ex, "Kafka consume error: {Reason}", ex.Error.Reason);
                    await Task.Delay(1000, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task HandleMessageAsync(ConsumeResult<string, string> cr, CancellationToken stoppingToken)
    {
        var value = cr.Message.Value;

        if (string.IsNullOrWhiteSpace(value))
        {
            consumer.Commit(cr);
            return;
        }

        try
        {
            // Minimal envelope we rely on
            var envelope = JsonSerializer.Deserialize<Envelope>(value, JsonOptions)
                ?? throw new InvalidOperationException("Null deserialized envelope.");

            if (string.IsNullOrWhiteSpace(envelope.Payload) || string.IsNullOrWhiteSpace(envelope.Type))
            {
                consumer.Commit(cr);
                return;
            }

            if (eventTypeResolver.TryResolve(envelope.Type, out var eventType) && eventType is not null)
            {
                var @event = JsonSerializer.Deserialize(envelope.Payload, eventType, JsonOptions);
                if (@event is not null)
                {
                    await mediator.Send(@event, stoppingToken);
                    consumer.Commit(cr);
                    return;
                }
            }

            consumer.Commit(cr);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to process Kafka message. Partition={Partition}, Offset={Offset}", cr.Partition, cr.Offset);
        }
    }

    private sealed record Envelope(string Type, string Payload);
}
