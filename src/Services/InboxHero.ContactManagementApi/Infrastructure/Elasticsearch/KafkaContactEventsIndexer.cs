using System.Text.Json;

using Confluent.Kafka;

using Elastic.Clients.Elasticsearch;

using InboxHero.Shared.Outbox;

namespace InboxHero.ContactManagementApi.Infrastructure.Elasticsearch;

public sealed class KafkaContactEventsIndexer(
    ILogger<KafkaContactEventsIndexer> logger,
    ElasticsearchClient esClient,
    IConsumer<string, string> consumer) : BackgroundService
{
    private const string TopicName = "contact-events";
    private const string IndexName = "contact";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await EnsureIndexExists(stoppingToken);

        consumer.Subscribe(TopicName);
        logger.LogInformation("Subscribed to Kafka topic '{TopicName}'.", TopicName);

        await ConsumeMessages(stoppingToken);
    }

    private async Task ConsumeMessages(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? cr;
                try
                {
                    cr = consumer.Consume(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (cr is null || cr.IsPartitionEOF) continue;

                var key = cr.Message.Key ?? Guid.NewGuid().ToString("N");
                var value = cr.Message.Value;

                if (string.IsNullOrWhiteSpace(value))
                {
                    consumer.Commit(cr);
                    continue;
                }

                try
                {
                    var envelope = JsonSerializer.Deserialize<OutboxMessage>(value, JsonOptions)
                        ?? throw new InvalidOperationException("Null deserialized envelope.");

                    if (string.IsNullOrWhiteSpace(envelope.Payload))
                    {
                        consumer.Commit(cr);
                        continue;
                    }

                    ContactEventPayload? payload;
                    try
                    {
                        // Payload is an event wrapper: { "Contact": { ... } }
                        payload = JsonSerializer.Deserialize<ContactEventPayload>(envelope.Payload!, JsonOptions);
                        if (payload?.Contact is null)
                        {
                            consumer.Commit(cr);
                            continue;
                        }
                    }
                    catch
                    {
                        consumer.Commit(cr);
                        continue;
                    }

                    var c = payload.Contact;

                    // Build a flat ES document (don’t index the domain aggregate)
                    var doc = new ContactElasticSearchDocument
                    {
                        TenantId = envelope.TenantId,
                        Id = c.Id,
                        Email = c.Email,
                        FirstName = c.FirstName,
                        LastName = c.LastName,
                        CreatedAt = c.CreatedAt,
                        LastModifiedAt = c.LastModifiedAt
                    };

                    // Use deterministic id to make indexing idempotent
                    var esId = string.IsNullOrWhiteSpace(envelope.Id)
                        ? key
                        : $"{envelope.TenantId}:{envelope.Id}";

                    var indexResponse = await esClient.IndexAsync(doc, i => i.Index(IndexName).Id(esId), stoppingToken);
                    if (!indexResponse.IsValidResponse)
                    {
                        throw new Exception(indexResponse.DebugInformation);
                    }

                    consumer.Commit(cr);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex,
                        "Failed to index Kafka message. Partition={Partition}, Offset={Offset}",
                        cr.Partition, cr.Offset);
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                }
            }
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task EnsureIndexExists(CancellationToken stoppingToken)
    {
        // Ensure index exists
        try
        {
            var exists = await esClient.Indices.ExistsAsync(IndexName, stoppingToken);
            if (!exists.Exists)
            {
                await esClient.Indices.CreateAsync(IndexName, c => c.AddAlias(IndexName), stoppingToken);
                logger.LogInformation("Created Elasticsearch index '{IndexName}'.", IndexName);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed ensuring Elasticsearch index '{IndexName}'. Continuing.", IndexName);
        }
    }

    // DTOs matching payload and ES document
    private sealed class ContactEventPayload
    {
        public ContactElasticSearchDocument? Contact { get; set; }
    }

}

internal class ContactElasticSearchDocument
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Email { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastModifiedAt { get; set; }
}
